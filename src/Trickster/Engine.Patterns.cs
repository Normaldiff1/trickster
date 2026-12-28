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

		private const string HostFakeName = "www.google.com";

		private const int FakeHostRepeats = 1;

		private const int SynDataMaxPerFlow = 2;

		private static byte[] _multiPattern;

		private static byte[] _googlePattern;

		private static long _synData;

		public static bool SynDataEnabled;

		private static readonly Dictionary<string, int> SynDataFlows = new Dictionary<string, int>(StringComparer.Ordinal);

		public static long SynDataCount
		{
			get
			{
				return Interlocked.Read(ref _synData);
			}
		}

		private static bool SendSplitPatternFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen, byte[] pat, int fakes, int ovlMax, int pos)
		{
			if (fakes > 0 && !Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (pat == null || pat.Length == 0 || fl == null || fl.Buf == null || fl.Len <= 0)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			int len = fl.Len;
			int num = ((ovlMax <= 0 || pat.Length < ovlMax) ? pat.Length : ovlMax);
			if (len <= pos + 8 || num <= 0)
			{
				return false;
			}
			uint baseSeq = fl.BaseSeq;
			for (int i = 0; i < fakes; i++)
			{
				if (!EmitRaw(packet, ipHdr, hdrLen, pat, baseSeq, addr, true))
				{
					return false;
				}
			}
			byte[] array = new byte[num + pos];
			for (int j = 0; j < num; j++)
			{
				array[j] = pat[j % pat.Length];
			}
			Buffer.BlockCopy(fl.Buf, 0, array, num, pos);
			if (!EmitRaw(packet, ipHdr, hdrLen, array, baseSeq - (uint)num, addr, false))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, hdrLen, fl.Buf, pos, len - pos, baseSeq + (uint)pos, addr, false, fl.Mss);
		}

		private static bool SendMultiDisorderFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			byte[] array = ((_multiPattern != null && _multiPattern.Length > 0) ? _multiPattern : _googlePattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			int len = fl.Len;
			int num = len / 2;
			int off;
			int nlen;
			if (FindSniPos(fl.Buf, 0, len, out off, out nlen) && nlen > 4)
			{
				int num2 = off + nlen / 2;
				if (num2 > 2 && num2 < len - 8)
				{
					num = num2;
				}
			}
			List<int> list = new List<int>();
			list.Add(1);
			if (num > 2 && num < len - 2)
			{
				list.Add(num);
			}
			uint baseSeq = fl.BaseSeq;
			for (int i = 0; i < FakeRepeats; i++)
			{
				if (!EmitRaw(packet, ipHdr, hdrLen, array, baseSeq, addr, true, -10000 * (i + 1)))
				{
					return false;
				}
			}
			for (int num3 = list.Count - 1; num3 >= 0; num3--)
			{
				int num4 = list[num3];
				int num5 = ((num3 + 1 < list.Count) ? list[num3 + 1] : len);
				if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num4, num5 - num4, baseSeq + (uint)num4, addr, false, fl.Mss))
				{
					return false;
				}
			}
			return EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, list[0], baseSeq, addr, false, fl.Mss);
		}

		private static bool SendFakeDSplitFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			byte[] array = ((_googlePattern != null && _googlePattern.Length > 0) ? _googlePattern : _multiPattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			int len = fl.Len;
			int num = 1;
			if (num <= 0 || num > len - 8)
			{
				return false;
			}
			uint baseSeq = fl.BaseSeq;
			int count = num;
			int count2 = len - num;
			byte[] array2 = TemplateSlice(array, count);
			byte[] array3 = TemplateSlice(array, count2);
			if (array2 == null || array3 == null)
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, hdrLen, array2, baseSeq, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, count, baseSeq, addr, false, fl.Mss))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, hdrLen, array2, baseSeq, addr, true))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, hdrLen, array3, baseSeq + (uint)num, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num, count2, baseSeq + (uint)num, addr, false, fl.Mss))
			{
				return false;
			}
			return EmitRaw(packet, ipHdr, hdrLen, array3, baseSeq + (uint)num, addr, true);
		}

		private static byte[] CustomPattern(int pat)
		{
			if (pat == 1)
			{
				return _multiPattern;
			}
			if (pat == 2)
			{
				return _googlePattern;
			}
			if (pat == 3)
			{
				return _pattern;
			}
			return null;
		}

		private static bool SendCustomFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen, CustomStrategy spec)
		{
			if (spec == null || fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			if (spec.Fakes > 0 && (spec.Fool & 16) != 0 && !Md5Insertable(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			bool breakTs = (spec.Fool & 1) != 0;
			bool tsUp = (spec.Fool & 8) != 0;
			if ((breakTs || tsUp) && !HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			int len = fl.Len;
			int off;
			int nlen;
			bool flag2 = FindSniPos(fl.Buf, 0, len, out off, out nlen);
			int mid = flag2 ? (off + nlen / 2) : (len / 2);
			List<int> list = new List<int>();
			string[] array = spec.Cuts.Split(',');
			foreach (string text in array)
			{
				string text2 = text.Trim();
				if (text2.Length != 0)
				{
					int result = -1;
					int delta;
					if (text2 == "mid")
					{
						result = mid;
					}
					else if (text2.StartsWith("mid+") && int.TryParse(text2.Substring(4), out delta))
					{
						result = mid + delta;
					}
					else if (text2.StartsWith("mid-") && int.TryParse(text2.Substring(4), out delta))
					{
						result = mid - delta;
					}
					else if (!int.TryParse(text2, out result))
					{
						continue;
					}
					if (result > 0 && result < len - 4 && !list.Contains(result))
					{
						list.Add(result);
					}
				}
			}
			if (list.Count == 0)
			{
				return false;
			}
			list.Sort();
			byte[] array2 = null;
			if (spec.Ovl > 0)
			{
				array2 = CustomPattern(spec.Pat);
				if (array2 == null || array2.Length == 0)
				{
					return false;
				}
			}
			byte[] patSlice = null;
			if (spec.Pat != 0 && array2 == null)
			{
				byte[] pat = CustomPattern(spec.Pat);
				if (pat != null && pat.Length > 0)
				{
					patSlice = TemplateSlice(pat, Math.Min(pat.Length, 664));
				}
			}
			uint baseSeq = fl.BaseSeq;
			int num = (((spec.Fool & 2) != 0) ? (-10000) : 0);
			byte[] array3 = new byte[Math.Min(len, 664)];
			bool md5 = (spec.Fool & 16) != 0;
			bool badSum = (spec.Fool & 4) != 0;
			int ackDrop = ((spec.Fool & 32) != 0) ? ((FakeAckDrop != 0) ? FakeAckDrop : 69000) : 0;
			for (int j = 0; j < spec.Fakes; j++)
			{
				byte[] payload = ((array2 != null && spec.Ovl > 0) ? array2 : ((patSlice != null) ? patSlice : array3));
				EmitOpts opts = new EmitOpts();
				opts.BreakTs = breakTs;
				opts.TsUp = tsUp;
				opts.BadSeqDelta = num * (j + 1);
				opts.Ttl = spec.Ttl;
				opts.Md5 = md5;
				opts.BadSum = badSum;
				opts.AckDrop = ackDrop;
				opts.Manual = true;
				opts.Fake = true;
				if (!EmitRaw(packet, ipHdr, hdrLen, payload, baseSeq, addr, opts))
				{
					return false;
				}
			}
			if (spec.Ovl > 0 && array2 != null)
			{
				int num2 = spec.Ovl;
				if (array2.Length < num2)
				{
					num2 = array2.Length;
				}
				int num3 = list[0];
				if (len <= num3 + 8 || num2 <= 0)
				{
					return false;
				}
				byte[] array4 = new byte[num2 + num3];
				for (int k = 0; k < num2; k++)
				{
					array4[k] = array2[k % array2.Length];
				}
				Buffer.BlockCopy(fl.Buf, 0, array4, num2, num3);
				if (!EmitRaw(packet, ipHdr, hdrLen, array4, baseSeq - (uint)num2, addr, false))
				{
					return false;
				}
			}
			List<int> list2 = new List<int>();
			list2.Add(0);
			list2.AddRange(list);
			list2.Add(len);
			if (spec.Ovl > 0)
			{
				list2.RemoveAt(0);
			}
			for (int l = 0; l < list2.Count - 1; l++)
			{
				int num4 = (spec.Reverse ? (list2.Count - 2 - l) : l);
				int num5 = list2[num4];
				int num6 = list2[num4 + 1] - num5;
				if (num6 > 0 && !EmitPart(packet, ipHdr, hdrLen, fl.Buf, num5, num6, baseSeq + (uint)num5, addr, false, fl.Mss))
				{
					return false;
				}
			}
			return true;
		}

		private static bool SendHostFakeSplitFromBuffer(Flow fl, int posHost, int sniLen, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			byte[] array = FakeHostBytes(sniLen);
			if (array == null || posHost <= 0)
			{
				return false;
			}
			int num = posHost + sniLen;
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, posHost, fl.BaseSeq, addr, false, fl.Mss))
			{
				return false;
			}
			for (int i = 0; i < 1; i++)
			{
				if (!EmitRaw(packet, ipHdr, hdrLen, (byte[])array.Clone(), fl.BaseSeq + (uint)posHost, addr, true))
				{
					return false;
				}
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, posHost, sniLen, fl.BaseSeq + (uint)posHost, addr, false, fl.Mss))
			{
				return false;
			}
			for (int j = 0; j < 1; j++)
			{
				if (!EmitRaw(packet, ipHdr, hdrLen, (byte[])array.Clone(), fl.BaseSeq + (uint)posHost, addr, true))
				{
					return false;
				}
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num, fl.Len - num, fl.BaseSeq + (uint)num, addr, false, fl.Mss))
			{
				return false;
			}
			return true;
		}

		private static bool SendLongDisorderFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (fl == null || fl.Buf == null || fl.Len < 64)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			byte[] array = ((_multiPattern != null && _multiPattern.Length > 0) ? _multiPattern : _googlePattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			int len = fl.Len;
			int num4 = len / 2;
			int off;
			int nlen;
			if (FindSniPos(fl.Buf, 0, len, out off, out nlen) && nlen > 4)
			{
				int num5 = off + nlen + 32;
				if (num5 > 2 && num5 < len - 8)
				{
					num4 = num5;
				}
			}
			if (num4 <= 2 || num4 >= len - 2)
			{
				return false;
			}
			uint baseSeq = fl.BaseSeq;
			for (int i = 0; i < FakeRepeats; i++)
			{
				if (!EmitRaw(packet, ipHdr, hdrLen, array, baseSeq, addr, true, -10000 * (i + 1)))
				{
					return false;
				}
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num4, len - num4, baseSeq + (uint)num4, addr, false, fl.Mss))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, 1, num4 - 1, baseSeq + 1u, addr, false, fl.Mss))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, 1, baseSeq, addr, false, fl.Mss);
		}

		private static bool SendFakeGoogleDisorderFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (_googlePattern == null || _googlePattern.Length == 0)
			{
				return false;
			}
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			int len = fl.Len;
			int num4 = len / 2;
			int off;
			int nlen;
			if (FindSniPos(fl.Buf, 0, len, out off, out nlen) && nlen > 4)
			{
				int num5 = off + nlen / 2;
				if (num5 > 2 && num5 < len - 8)
				{
					num4 = num5;
				}
			}
			if (num4 <= 2 || num4 >= len - 2)
			{
				return false;
			}
			uint baseSeq = fl.BaseSeq;
			for (int i = 0; i < FakeRepeats; i++)
			{
				if (!EmitRaw(packet, ipHdr, hdrLen, _googlePattern, baseSeq, addr, true, -10000 * (i + 1)))
				{
					return false;
				}
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num4, len - num4, baseSeq + (uint)num4, addr, false, fl.Mss))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, 1, num4 - 1, baseSeq + 1u, addr, false, fl.Mss))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, 1, baseSeq, addr, false, fl.Mss);
		}

		private static bool SendHfsMidFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			int len = fl.Len;
			int off;
			int nlen;
			if (!FindSniPos(fl.Buf, 0, len, out off, out nlen))
			{
				return false;
			}
			int num3 = off;
			int num4 = off + nlen;
			if (num3 <= 0 || num4 > len || nlen < 2)
			{
				return false;
			}
			int mid = num3 + nlen / 2;
			byte[] array = FakeHostBytes(nlen);
			if (array == null)
			{
				return false;
			}
			uint baseSeq = fl.BaseSeq;
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, num3, baseSeq, addr, false, fl.Mss))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, hdrLen, (byte[])array.Clone(), baseSeq + (uint)num3, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num3, mid - num3, baseSeq + (uint)num3, addr, false, fl.Mss))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, mid, num4 - mid, baseSeq + (uint)mid, addr, false, fl.Mss))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, hdrLen, (byte[])array.Clone(), baseSeq + (uint)num3, addr, true))
			{
				return false;
			}
			if (len > num4 && !EmitPart(packet, ipHdr, hdrLen, fl.Buf, num4, len - num4, baseSeq + (uint)num4, addr, false, fl.Mss))
			{
				return false;
			}
			return true;
		}

		// Буферизованные варианты 8..11 (склейка ClientHello): тот же рисунок, что и в прямом пути ApplySni,
		// но данные берутся из собранного потока fl.Buf/fl.Len (ревью DeepSeek staging112, MAJOR 1).
		private static int MidSniPosBuf(byte[] buf, int len)
		{
			int off;
			int nlen;
			if (FindSniPos(buf, 0, len, out off, out nlen) && nlen >= 4)
			{
				return off + nlen / 2;
			}
			return len / 2;
		}

		private static bool SendSdMultiDisorderFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			int len = fl.Len;
			uint baseSeq = fl.BaseSeq;
			int num4 = MidSniPosBuf(fl.Buf, len);
			List<int> list = new List<int>();
			list.Add(1);
			if (num4 > 2 && num4 < len - 8)
			{
				list.Add(num4);
			}
			for (int i = list.Count - 1; i >= 0; i--)
			{
				int num6 = list[i];
				int num7 = ((i + 1 < list.Count) ? list[i + 1] : len);
				if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num6, num7 - num6, baseSeq + (uint)num6, addr, false, fl.Mss))
				{
					return false;
				}
			}
			return EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, list[0], baseSeq, addr, false, fl.Mss);
		}

		private static bool SendFakeDsModFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			int len = fl.Len;
			int num3 = 1;
			int num4 = JitterSplit(MidSniPosBuf(fl.Buf, len), len);
			if (num4 > 2 && num4 < len - 8)
			{
				num3 = num4;
			}
			if (num3 <= 0 || num3 > len - 8)
			{
				return false;
			}
			uint baseSeq = fl.BaseSeq;
			int num7 = len - num3;
			byte[] array = new byte[num3];
			byte[] array2 = new byte[num7];
			Buffer.BlockCopy(fl.Buf, 0, array, 0, num3);
			Buffer.BlockCopy(fl.Buf, num3, array2, 0, num7);
			if (!EmitRaw(packet, ipHdr, hdrLen, array, baseSeq, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, num3, baseSeq, addr, false, fl.Mss))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, hdrLen, array, baseSeq, addr, true))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, hdrLen, array2, baseSeq + (uint)num3, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num3, num7, baseSeq + (uint)num3, addr, false, fl.Mss))
			{
				return false;
			}
			return EmitRaw(packet, ipHdr, hdrLen, array2, baseSeq + (uint)num3, addr, true);
		}

		private static bool SendHfsModFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (!Md5Fits(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, hdrLen - ipHdr))
			{
				return false;
			}
			byte[] array = ((_googlePattern != null && _googlePattern.Length > 0) ? _googlePattern : _multiPattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			int len = fl.Len;
			int num3 = MidSniPosBuf(fl.Buf, len);
			if (num3 < 2 || num3 > len - 2)
			{
				return false;
			}
			uint baseSeq = fl.BaseSeq;
			if (!EmitRaw(packet, ipHdr, hdrLen, array, baseSeq + (uint)num3, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, num3, len - num3, baseSeq + (uint)num3, addr, false, fl.Mss))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, num3, baseSeq, addr, false, fl.Mss);
		}

		private static bool SendSplitPosFromBuffer(Flow fl, byte[] packet, byte[] addr, int ipHdr, int hdrLen)
		{
			if (fl == null || fl.Buf == null || fl.Len < 32)
			{
				return false;
			}
			int len = fl.Len;
			uint baseSeq = fl.BaseSeq;
			int num4 = JitterSplit(MidSniPosBuf(fl.Buf, len), len);
			if (num4 < 2 || num4 > len - 8)
			{
				return false;
			}
			int[] array = new int[4] { 0, 1, num4, num4 + 2 };
			if (!EmitPart(packet, ipHdr, hdrLen, fl.Buf, 0, 1, baseSeq, addr, false, fl.Mss))
			{
				return false;
			}
			for (int i = 1; i < array.Length; i++)
			{
				int num5 = array[i];
				int num6 = ((i + 1 < array.Length) ? array[i + 1] : len);
				if (num6 > num5 && !EmitPart(packet, ipHdr, hdrLen, fl.Buf, num5, num6 - num5, baseSeq + (uint)num5, addr, false, fl.Mss))
				{
					return false;
				}
			}
			return true;
		}

		private static bool SendMultiSplit(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			return SendSplitPattern(packet, len, addr, ipHdr, tcpHdr, _multiPattern, 8, 664, 1);
		}

		private static bool SendAlt6Split(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			return SendSplitPattern(packet, len, addr, ipHdr, tcpHdr, _googlePattern, 0, 0, 1);
		}

		private static bool SendMultiDisorder(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			byte[] array = ((_multiPattern != null && _multiPattern.Length > 0) ? _multiPattern : _googlePattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			uint num3 = SeqOf(packet, ipHdr);
			int num4 = num2 / 2;
			int off;
			int nlen;
			if (FindSniPos(packet, num, num2, out off, out nlen) && nlen > 4)
			{
				int num5 = off + nlen / 2;
				if (num5 > 2 && num5 < num2 - 8)
				{
					num4 = num5;
				}
			}
			List<int> list = new List<int>();
			list.Add(1);
			if (num4 > 2 && num4 < num2 - 2)
			{
				list.Add(num4);
			}
			for (int i = 0; i < FakeRepeats; i++)
			{
				if (!EmitRaw(packet, ipHdr, num, array, num3, addr, true, -10000 * (i + 1)))
				{
					return false;
				}
			}
			for (int num6 = list.Count - 1; num6 >= 0; num6--)
			{
				int num7 = list[num6];
				int num8 = ((num6 + 1 < list.Count) ? list[num6 + 1] : num2);
				if (!EmitPart(packet, ipHdr, num, packet, num + num7, num8 - num7, num3 + (uint)num7, addr, false, 1400))
				{
					return false;
				}
			}
			return EmitPart(packet, ipHdr, num, packet, num, list[0], num3, addr, false, 1400);
		}

		private static bool SendFakeDSplit(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			byte[] array = ((_googlePattern != null && _googlePattern.Length > 0) ? _googlePattern : _multiPattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			int num3 = 1;
			if (num3 <= 0 || num3 > num2 - 8)
			{
				return false;
			}
			uint num4 = SeqOf(packet, ipHdr);
			int count = num3;
			int count2 = num2 - num3;
			byte[] array2 = TemplateSlice(array, count);
			byte[] array3 = TemplateSlice(array, count2);
			if (array2 == null || array3 == null)
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, num, array2, num4, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, num, packet, num, count, num4, addr, false, 1400))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, num, array2, num4, addr, true))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, num, array3, num4 + (uint)num3, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, num, packet, num + num3, count2, num4 + (uint)num3, addr, false, 1400))
			{
				return false;
			}
			return EmitRaw(packet, ipHdr, num, array3, num4 + (uint)num3, addr, true);
		}

		private static bool SendSdMultiDisorder(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			uint num3 = SeqOf(packet, ipHdr);
			int num4 = MidSniPos(packet, num, num2);
			List<int> list = new List<int>();
			list.Add(1);
			if (num4 > 2 && num4 < num2 - 8)
			{
				list.Add(num4);
			}
			for (int num5 = list.Count - 1; num5 >= 0; num5--)
			{
				int num6 = list[num5];
				int num7 = ((num5 + 1 < list.Count) ? list[num5 + 1] : num2);
				if (!EmitPart(packet, ipHdr, num, packet, num + num6, num7 - num6, num3 + (uint)num6, addr, false, 1400))
				{
					return false;
				}
			}
			return EmitPart(packet, ipHdr, num, packet, num, list[0], num3, addr, false, 1400);
		}

		private static bool SendFakeDsMod(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num3 = 1;
			int num4 = JitterSplit(MidSniPos(packet, num, num2), num2);
			if (num4 > 2 && num4 < num2 - 8)
			{
				num3 = num4;
			}
			if (num3 <= 0 || num3 > num2 - 8)
			{
				return false;
			}
			uint num5 = SeqOf(packet, ipHdr);
			int num6 = num3;
			int num7 = num2 - num3;
			byte[] array = new byte[num6];
			byte[] array2 = new byte[num7];
			Buffer.BlockCopy(packet, num, array, 0, num6);
			Buffer.BlockCopy(packet, num + num3, array2, 0, num7);
			if (!EmitRaw(packet, ipHdr, num, array, num5, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, num, packet, num, num6, num5, addr, false, 1400))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, num, array, num5, addr, true))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, num, array2, num5 + (uint)num3, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, num, packet, num + num3, num7, num5 + (uint)num3, addr, false, 1400))
			{
				return false;
			}
			return EmitRaw(packet, ipHdr, num, array2, num5 + (uint)num3, addr, true);
		}

		private static bool SendHfsMod(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			byte[] array = ((_googlePattern != null && _googlePattern.Length > 0) ? _googlePattern : _multiPattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			int num3 = MidSniPos(packet, num, num2);
			if (num3 < 2 || num3 > num2 - 2)
			{
				return false;
			}
			uint num4 = SeqOf(packet, ipHdr);
			if (!EmitRaw(packet, ipHdr, num, array, num4 + (uint)num3, addr, true))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, num, packet, num + num3, num2 - num3, num4 + (uint)num3, addr, false, 1400))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, num, packet, num, num3, num4, addr, false, 1400);
		}

		private static bool SendSplitPos(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			uint num3 = SeqOf(packet, ipHdr);
			int num4 = JitterSplit(MidSniPos(packet, num, num2), num2);
			if (num4 < 2 || num4 > num2 - 8)
			{
				return false;
			}
			int[] array = new int[4]
			{
				0,
				1,
				num4,
				num4 + 2
			};
			if (!EmitPart(packet, ipHdr, num, packet, num, 1, num3, addr, false, 1400))
			{
				return false;
			}
			for (int i = 1; i < array.Length; i++)
			{
				int num5 = array[i];
				int num6 = ((i + 1 < array.Length) ? array[i + 1] : num2);
				if (num6 > num5 && !EmitPart(packet, ipHdr, num, packet, num + num5, num6 - num5, num3 + (uint)num5, addr, false, 1400))
				{
					return false;
				}
			}
			return true;
		}

		private static bool SendSabotage(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			byte[] array = ((_googlePattern != null && _googlePattern.Length > 0) ? _googlePattern : _multiPattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			uint seq = SeqOf(packet, ipHdr);
			for (int i = 0; i < FakeRepeats + 1; i++)
			{
				if (!EmitRaw(packet, ipHdr, num, array, seq, addr, true, -10000 * (i + 1)))
				{
					return false;
				}
			}
			return SendMultiDisorder(packet, len, addr, ipHdr, tcpHdr);
		}

		private static bool MaybeSendSynData(byte[] packet, uint readLen, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!SynDataEnabled)
			{
				return false;
			}
			if (readLen < (uint)(ipHdr + 20) || ipHdr + tcpHdr > (int)readLen)
			{
				return false;
			}
			byte b = packet[ipHdr + 13];
			if ((b & 2) == 0 || (b & 0x10) != 0)
			{
				return false;
			}
			if ((int)readLen > ipHdr + tcpHdr)
			{
				return false;
			}
			if (HasTfoOption(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			uint seq = SeqOf(packet, ipHdr);
			string key = FlowKey(packet, ipHdr);
			int value;
			if (SynDataFlows.TryGetValue(key, out value))
			{
				if (value >= 2)
				{
					return false;
				}
			}
			else if (SynDataFlows.Count > 512)
			{
				SynDataFlows.Clear();
			}
			byte[] payload = new byte[16];
			if (!EmitRaw(packet, ipHdr, ipHdr + tcpHdr, payload, seq, addr, false))
			{
				return false;
			}
			SynDataFlows[key] = value + 1;
			Interlocked.Increment(ref _synData);
			return true;
		}

		private static bool HasTfoOption(byte[] packet, int ipHdr, int tcpHdr)
		{
			int num = ipHdr + 20;
			int num2 = ipHdr + tcpHdr;
			if (num > num2)
			{
				return true;
			}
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
					return true;
				}
				int num3 = packet[num + 1];
				if (num3 < 2 || num + num3 > num2)
				{
					return true;
				}
				switch (b)
				{
				case 34:
					return true;
				case 254:
					if (num3 >= 6)
					{
						int num4 = (packet[num + 2] << 8) | packet[num + 3];
						if (num4 == 63881)
						{
							return true;
						}
					}
					break;
				}
				num += num3;
			}
			return false;
		}

		private static bool SendSplitPattern(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr, byte[] pat, int fakes, int ovlMax, int pos)
		{
			if (fakes > 0 && !Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			if (pat == null || pat.Length == 0)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			int num3 = ((ovlMax <= 0 || pat.Length < ovlMax) ? pat.Length : ovlMax);
			if (num2 <= pos + 8 || num3 <= 0)
			{
				return false;
			}
			uint num4 = SeqOf(packet, ipHdr);
			for (int i = 0; i < fakes; i++)
			{
				if (!EmitRaw(packet, ipHdr, num, pat, num4, addr, true))
				{
					return false;
				}
			}
			byte[] array = new byte[num3 + pos];
			for (int j = 0; j < num3; j++)
			{
				array[j] = pat[j % pat.Length];
			}
			Buffer.BlockCopy(packet, num, array, num3, pos);
			if (!EmitRaw(packet, ipHdr, num, array, num4 - (uint)num3, addr, false))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, num, packet, num + pos, num2 - pos, num4 + (uint)pos, addr, false, 1400);
		}

		private static bool SendLongDisorder(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 64)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			byte[] array = ((_multiPattern != null && _multiPattern.Length > 0) ? _multiPattern : _googlePattern);
			if (array == null || array.Length == 0)
			{
				return false;
			}
			uint num3 = SeqOf(packet, ipHdr);
			int num4 = num2 / 2;
			int off;
			int nlen;
			if (FindSniPos(packet, num, num2, out off, out nlen) && nlen > 4)
			{
				int num5 = off + nlen + 32;
				if (num5 > 2 && num5 < num2 - 8)
				{
					num4 = num5;
				}
			}
			if (num4 <= 2 || num4 >= num2 - 2)
			{
				return false;
			}
			for (int i = 0; i < FakeRepeats; i++)
			{
				if (!EmitRaw(packet, ipHdr, num, array, num3, addr, true, -10000 * (i + 1)))
				{
					return false;
				}
			}
			if (!EmitPart(packet, ipHdr, num, packet, num + num4, num2 - num4, num3 + (uint)num4, addr, false, 1400))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, num, packet, num + 1, num4 - 1, num3 + 1u, addr, false, 1400))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, num, packet, num, 1, num3, addr, false, 1400);
		}

		private static bool SendFakeGoogleDisorder(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (_googlePattern == null || _googlePattern.Length == 0)
			{
				return false;
			}
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			if (num2 < 32)
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			uint num3 = SeqOf(packet, ipHdr);
			int num4 = num2 / 2;
			int off;
			int nlen;
			if (FindSniPos(packet, num, num2, out off, out nlen) && nlen > 4)
			{
				int num5 = off + nlen / 2;
				if (num5 > 2 && num5 < num2 - 8)
				{
					num4 = num5;
				}
			}
			if (num4 <= 2 || num4 >= num2 - 2)
			{
				return false;
			}
			for (int i = 0; i < FakeRepeats; i++)
			{
				if (!EmitRaw(packet, ipHdr, num, _googlePattern, num3, addr, true, -10000 * (i + 1)))
				{
					return false;
				}
			}
			if (!EmitPart(packet, ipHdr, num, packet, num + num4, num2 - num4, num3 + (uint)num4, addr, false, 1400))
			{
				return false;
			}
			if (!EmitPart(packet, ipHdr, num, packet, num + 1, num4 - 1, num3 + 1u, addr, false, 1400))
			{
				return false;
			}
			return EmitPart(packet, ipHdr, num, packet, num, 1, num3, addr, false, 1400);
		}

		private static bool SendFakeGoogleSplit(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			return SendSplitPattern(packet, len, addr, ipHdr, tcpHdr, _googlePattern, 8, 664, 1);
		}

		private static bool SendHfsMid(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			if (!HasTcpTimestamp(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			int off;
			int nlen;
			if (!FindSniPos(packet, num, num2, out off, out nlen))
			{
				return false;
			}
			int num3 = off;
			int num4 = off + nlen;
			if (num3 <= 0 || num4 > num2 || nlen < 2)
			{
				return false;
			}
			int mid = num3 + nlen / 2;
			byte[] array = FakeHostBytes(nlen);
			if (array == null)
			{
				return false;
			}
			uint num5 = SeqOf(packet, ipHdr);
			if (!EmitSegment(packet, ipHdr, num, 0, num3, num5, addr))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, num, (byte[])array.Clone(), num5 + (uint)num3, addr, true))
			{
				return false;
			}
			if (!EmitSegment(packet, ipHdr, num, num3, mid - num3, num5 + (uint)num3, addr))
			{
				return false;
			}
			if (!EmitSegment(packet, ipHdr, num, mid, num4 - mid, num5 + (uint)mid, addr))
			{
				return false;
			}
			if (!EmitRaw(packet, ipHdr, num, (byte[])array.Clone(), num5 + (uint)num3, addr, true))
			{
				return false;
			}
			if (num2 > num4 && !EmitSegment(packet, ipHdr, num, num4, num2 - num4, num5 + (uint)num4, addr))
			{
				return false;
			}
			return true;
		}
		private static bool SendHostFakeSplit(byte[] packet, uint len, byte[] addr, int ipHdr, int tcpHdr)
		{
			if (!Md5Fits(packet, ipHdr, tcpHdr))
			{
				return false;
			}
			int num = ipHdr + tcpHdr;
			int num2 = (int)len - num;
			int off;
			int nlen;
			if (!FindSniPos(packet, num, num2, out off, out nlen))
			{
				return false;
			}
			int num3 = off;
			int num4 = off + nlen;
			if (num3 <= 0 || num4 > num2)
			{
				return false;
			}
			byte[] array = FakeHostBytes(nlen);
			if (array == null)
			{
				return false;
			}
			uint num5 = SeqOf(packet, ipHdr);
			if (!EmitSegment(packet, ipHdr, num, 0, num3, num5, addr))
			{
				return false;
			}
			for (int i = 0; i < 1; i++)
			{
				byte[] payload = (byte[])array.Clone();
				if (!EmitRaw(packet, ipHdr, num, payload, num5 + (uint)num3, addr, true))
				{
					return false;
				}
			}
			if (!EmitSegment(packet, ipHdr, num, num3, nlen, num5 + (uint)num3, addr))
			{
				return false;
			}
			for (int j = 0; j < 1; j++)
			{
				byte[] payload2 = (byte[])array.Clone();
				if (!EmitRaw(packet, ipHdr, num, payload2, num5 + (uint)num3, addr, true))
				{
					return false;
				}
			}
			if (num2 > num4 && !EmitSegment(packet, ipHdr, num, num4, num2 - num4, num5 + (uint)num4, addr))
			{
				return false;
			}
			return true;
		}

		private static byte[] FakeHostBytes(int size)
		{
			string text = "www.google.com";
			if (string.IsNullOrEmpty(text) || size < 6)
			{
				return null;
			}
			char[] array = new char[size];
			if (size <= text.Length)
			{
				string text2 = text.Substring(text.Length - size);
				for (int i = 0; i < size; i++)
				{
					array[i] = text2[i];
				}
			}
			else
			{
				int num = size - text.Length;
				for (int j = 0; j < text.Length; j++)
				{
					array[num + j] = text[j];
				}
				array[--num] = '.';
				if (num > 0)
				{
					array[0] = (char)(97 + Rnd.Next(26));
					num--;
					for (int k = 1; k <= num; k++)
					{
						array[k] = "abcdefghijklmnopqrstuvwxyz0123456789"[Rnd.Next("abcdefghijklmnopqrstuvwxyz0123456789".Length)];
					}
				}
				else
				{
					array[0] = (char)(97 + Rnd.Next(26));
				}
			}
			return Encoding.ASCII.GetBytes(new string(array));
		}
    }
}

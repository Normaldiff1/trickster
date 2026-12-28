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

		public static string SelfTest()
		{
			StringBuilder stringBuilder = new StringBuilder();
			int num = 0;
			byte[] bytes = Encoding.ASCII.GetBytes("cdn.discordapp.com");
			int num2 = 8;
			int num3 = 9 + bytes.Length + num2;
			int num4 = 43 + num3;
			int num5 = 4 + num4;
			byte[] array = new byte[5 + num5];
			int num6 = 0;
			array[num6++] = 22;
			array[num6++] = 3;
			array[num6++] = 1;
			array[num6++] = (byte)(num5 >> 8);
			array[num6++] = (byte)(num5 & 0xFF);
			array[num6++] = 1;
			array[num6++] = (byte)(num4 >> 16);
			array[num6++] = (byte)(num4 >> 8);
			array[num6++] = (byte)(num4 & 0xFF);
			array[num6++] = 3;
			array[num6++] = 3;
			for (int i = 0; i < 32; i++)
			{
				array[num6++] = (byte)(i + 1);
			}
			array[num6++] = 0;
			array[num6++] = 0;
			array[num6++] = 2;
			array[num6++] = 19;
			array[num6++] = 1;
			array[num6++] = 1;
			array[num6++] = 0;
			array[num6++] = (byte)(num3 >> 8);
			array[num6++] = (byte)(num3 & 0xFF);
			array[num6++] = 0;
			array[num6++] = 0;
			array[num6++] = (byte)(5 + bytes.Length >> 8);
			array[num6++] = (byte)((5 + bytes.Length) & 0xFF);
			array[num6++] = (byte)(3 + bytes.Length >> 8);
			array[num6++] = (byte)((3 + bytes.Length) & 0xFF);
			array[num6++] = 0;
			array[num6++] = (byte)(bytes.Length >> 8);
			array[num6++] = (byte)(bytes.Length & 0xFF);
			Buffer.BlockCopy(bytes, 0, array, num6, bytes.Length);
			num6 += bytes.Length;
			array[num6++] = 0;
			array[num6++] = 21;
			array[num6++] = 0;
			array[num6++] = 4;
			array[num6++] = 0;
			array[num6++] = 0;
			array[num6++] = 0;
			array[num6++] = 0;
			int num7 = 20;
			int num8 = 32;
			byte[] array2 = new byte[num7 + num8 + array.Length];
			array2[0] = 69;
			array2[2] = (byte)(array2.Length >> 8);
			array2[3] = (byte)(array2.Length & 0xFF);
			array2[8] = 64;
			array2[9] = 6;
			array2[12] = 192;
			array2[13] = 168;
			array2[14] = 0;
			array2[15] = 2;
			array2[16] = 162;
			array2[17] = 159;
			array2[18] = 138;
			array2[19] = 232;
			int num9 = num7;
			array2[num9] = 192;
			array2[num9 + 1] = 0;
			array2[num9 + 2] = 1;
			array2[num9 + 3] = 187;
			array2[num9 + 4] = 0;
			array2[num9 + 5] = 0;
			array2[num9 + 6] = 0;
			array2[num9 + 7] = 1;
			array2[num9 + 12] = 128;
			array2[num9 + 13] = 24;
			array2[num9 + 20] = 1;
			array2[num9 + 21] = 1;
			array2[num9 + 22] = 8;
			array2[num9 + 23] = 10;
			array2[num9 + 24] = 0;
			array2[num9 + 25] = 0;
			array2[num9 + 26] = 48;
			array2[num9 + 27] = 57;
			array2[num9 + 28] = 0;
			array2[num9 + 29] = 0;
			array2[num9 + 30] = 0;
			array2[num9 + 31] = 7;
			Buffer.BlockCopy(array, 0, array2, num7 + num8, array.Length);
			byte[] addr = new byte[80];
			if (_multiPattern == null)
			{
				_multiPattern = new byte[664];
			}
			if (_googlePattern == null)
			{
				_googlePattern = new byte[681];
			}
			int off;
			int nlen;
			bool flag = FindSniPos(array2, num7 + num8, array.Length, out off, out nlen);
			string text = (flag ? Encoding.ASCII.GetString(array2, num7 + num8 + off, nlen) : "");
			if (!flag || text != "cdn.discordapp.com")
			{
				num++;
				stringBuilder.AppendLine("FAIL sni: разбор не сработал (" + text + ")");
			}
			else
			{
				stringBuilder.AppendLine("ok   sni: " + text + " на смещении " + off);
			}
			string text2 = ParseSni(array2, num7 + num8, array.Length);
			if (text2 != "cdn.discordapp.com")
			{
				num++;
				stringBuilder.AppendLine("FAIL ParseSni: " + ((text2 == null) ? "null" : text2));
			}
			else
			{
				stringBuilder.AppendLine("ok   ParseSni: " + text2);
			}
			_testSink = new List<TestSeg>();
			bool flag2 = SendHostFakeSplit(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink = _testSink;
			_testSink = null;
			int num10 = 5;
			if (!flag2)
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: не собрался");
			}
			else if (testSink.Count != num10)
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: сегментов " + testSink.Count + " (ожидалось " + num10 + ")");
			}
			else if (testSink[0].Seq != 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: первый seq " + testSink[0].Seq + " (ожидался 1)");
			}
			else if (testSink[0].Payload.Length != off)
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: до SNI " + testSink[0].Payload.Length + " байт вместо " + off);
			}
			else if (testSink[1].Payload.Length != nlen)
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: подделка длиной " + testSink[1].Payload.Length + " вместо " + nlen);
			}
			else if (SameSpan(testSink[1].Payload, 0, bytes, 0, nlen))
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: подделка совпала с настоящим хостом");
			}
			else if (testSink[2].Seq != (uint)(1 + off) || !SameSpan(testSink[2].Payload, 0, bytes, 0, nlen))
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: настоящий хост не на своём seq/месте");
			}
			else if (testSink[num10 - 1].Seq != (uint)(1 + (off + nlen)))
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs: seq хвоста " + testSink[num10 - 1].Seq);
			}
			else
			{
				stringBuilder.AppendLine("ok   hfs: сегментов " + testSink.Count + ", seq S, S+" + off + ", S+" + (off + nlen) + ", подделки по " + nlen + " б, TS испорчен");
			}
			int len = num7 + num8 + off + nlen;
			_testSink = new List<TestSeg>();
			bool flag3 = SendHostFakeSplit(array2, (uint)len, addr, num7, num8);
			int count = _testSink.Count;
			_testSink = null;
			if (!flag3)
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs-tail: пустой хвост после SNI ломает приём");
			}
			else
			{
				stringBuilder.AppendLine("ok   hfs-tail: пустой хвост после SNI собирается (" + count + " сегментов)");
			}
			byte[] fakeShort = FakeHostBytes(11);
			byte[] fakeLong = FakeHostBytes(15);
			string fakeShortText = (fakeShort == null) ? "" : Encoding.ASCII.GetString(fakeShort);
			string fakeLongText = (fakeLong == null) ? "" : Encoding.ASCII.GetString(fakeLong);
			byte[] fake5 = FakeHostBytes(5);
			byte[] fake10 = FakeHostBytes(10);
			byte[] fake14 = FakeHostBytes(14);
			if (fake5 != null || fakeShortText != ".google.com" || fakeShort.Length != 11 || fakeLongText.Length != 15 || !fakeLongText.EndsWith(".google.com", StringComparison.Ordinal) || Encoding.ASCII.GetString(fake10) != "google.com" || Encoding.ASCII.GetString(fake14) != "www.google.com")
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs-short: фейк 5 б=" + (fake5 == null ? "null" : fake5.Length.ToString()) + ", 10 б=" + Encoding.ASCII.GetString(fake10) + ", 11 б='" + fakeShortText + "' (ждали .google.com как в zapret), 14 б=" + Encoding.ASCII.GetString(fake14) + ", 15 б='" + fakeLongText + "'");
			}
			else
			{
				stringBuilder.AppendLine("ok   hfs-short: 11 б -> " + fakeShortText + ", 15 б -> " + fakeLongText);
			}
			_testSink = new List<TestSeg>();
			bool hfsMidOk = SendHfsMid(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSinkMid = _testSink;
			_testSink = null;
			int midPos = off + nlen / 2;
			if (!hfsMidOk || testSinkMid.Count != 6 || testSinkMid[0].Seq != 1 || testSinkMid[0].Payload.Length != off ||
				testSinkMid[1].Payload.Length != nlen || !testSinkMid[1].TsBroken || testSinkMid[1].Seq != (uint)(1 + off) || SameSpan(testSinkMid[1].Payload, 0, bytes, 0, nlen) ||
				testSinkMid[2].Seq != (uint)(1 + off) || testSinkMid[2].Payload.Length != nlen / 2 ||
				!SameSpan(testSinkMid[2].Payload, 0, bytes, 0, nlen / 2) ||
				testSinkMid[3].Seq != (uint)(1 + midPos) || testSinkMid[3].Payload.Length != nlen - nlen / 2 ||
				!SameSpan(testSinkMid[3].Payload, 0, bytes, nlen / 2, nlen - nlen / 2) ||
				testSinkMid[4].Payload.Length != nlen || !testSinkMid[4].TsBroken || testSinkMid[4].Seq != (uint)(1 + off) || SameSpan(testSinkMid[4].Payload, 0, bytes, 0, nlen) ||
				testSinkMid[5].Seq != (uint)(1 + off + nlen))
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs-mid: сегментов " + testSinkMid.Count + ", части хоста " + (testSinkMid.Count > 3 ? testSinkMid[2].Payload.Length + "+" + testSinkMid[3].Payload.Length : "?"));
			}
			else
			{
				stringBuilder.AppendLine("ok   hfs-mid: 6 сегментов, хост разрезан на " + (nlen / 2) + "+" + (nlen - nlen / 2) + " вокруг середины");
			}
			byte[] arrayNoTs = (byte[])array2.Clone();
			for (int k = num7 + 20; k < num7 + num8; k++)
			{
				arrayNoTs[k] = 1;
			}
			_testSink = new List<TestSeg>();
			bool hfsMidNoTs = SendHfsMid(arrayNoTs, (uint)arrayNoTs.Length, addr, num7, num8);
			int noTsCount = _testSink.Count;
			_testSink = null;
			if (hfsMidNoTs || noTsCount != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL hfs-mid-nots: без TS приём вернул " + hfsMidNoTs + ", сегментов " + noTsCount);
			}
			else
			{
				stringBuilder.AppendLine("ok   hfs-mid-nots: без TCP timestamp приём не применяется, сегментов 0");
			}
			Flow flowBuf = new Flow();
			flowBuf.BaseSeq = SeqOf(array2, num7);
			flowBuf.Buf = array;
			flowBuf.Len = array.Length;
			flowBuf.Mss = 1400;
			int hdrNum = num7 + num8;
			_testSink = new List<TestSeg>();
			bool f13 = SendLongDisorderFromBuffer(flowBuf, array2, addr, num7, hdrNum);
			List<TestSeg> sink13 = _testSink;
			int fakes13 = 0;
			foreach (TestSeg seg in sink13)
			{
				if (seg.TsBroken)
				{
					fakes13++;
				}
			}
			_testSink = new List<TestSeg>();
			bool f14 = SendFakeGoogleDisorderFromBuffer(flowBuf, array2, addr, num7, hdrNum);
			List<TestSeg> sink14 = _testSink;
			int fakes14 = 0;
			bool fake14ok = true;
			foreach (TestSeg seg in sink14)
			{
				if (seg.TsBroken)
				{
					fakes14++;
					if (seg.Payload.Length != _googlePattern.Length || !SameSpan(seg.Payload, 0, _googlePattern, 0, _googlePattern.Length))
					{
						fake14ok = false;
					}
				}
			}
			_testSink = new List<TestSeg>();
			bool f15 = SendSplitPatternFromBuffer(flowBuf, array2, addr, num7, hdrNum, _googlePattern, 8, 664, 1);
			List<TestSeg> sink15 = _testSink;
			int fakes15 = 0;
			bool fake15ok = true;
			foreach (TestSeg seg in sink15)
			{
				if (seg.TsBroken)
				{
					fakes15++;
					if (seg.Payload.Length != _googlePattern.Length || !SameSpan(seg.Payload, 0, _googlePattern, 0, _googlePattern.Length))
					{
						fake15ok = false;
					}
				}
			}
			_testSink = new List<TestSeg>();
			bool f16 = SendHfsMidFromBuffer(flowBuf, array2, addr, num7, hdrNum);
			List<TestSeg> sink16 = _testSink;
			int fakes16 = 0;
			foreach (TestSeg seg in sink16)
			{
				if (seg.TsBroken)
				{
					fakes16++;
				}
			}
			_testSink = new List<TestSeg>();
			bool f8 = SendSdMultiDisorderFromBuffer(flowBuf, array2, addr, num7, hdrNum);
			List<TestSeg> sink8 = _testSink;
			_testSink = new List<TestSeg>();
			bool f9 = SendFakeDsModFromBuffer(flowBuf, array2, addr, num7, hdrNum);
			List<TestSeg> sink9 = _testSink;
			_testSink = new List<TestSeg>();
			bool f10 = SendHfsModFromBuffer(flowBuf, array2, addr, num7, hdrNum);
			List<TestSeg> sink10 = _testSink;
			_testSink = new List<TestSeg>();
			bool f11 = SendSplitPosFromBuffer(flowBuf, array2, addr, num7, hdrNum);
			List<TestSeg> sink11 = _testSink;
			_testSink = null;
			int n8 = sink8.Count;
			int n9 = sink9.Count;
			int n10 = sink10.Count;
			int n11 = sink11.Count;
			bool fb811Ok = f8 && f9 && f10 && f11 && n8 >= 3 && n9 >= 6 && n10 >= 3 && n11 >= 4;
			List<TestSeg>[] fb811 = new List<TestSeg>[] { sink8, sink9, sink10, sink11 };
			for (int q = 0; fb811Ok && q < fb811.Length; q++)
			{
				bool[] fbCovered = new bool[flowBuf.Len];
				int fbCount = 0;
				foreach (TestSeg seg in fb811[q])
				{
					if (seg.TsBroken)
					{
						continue;
					}
					long fbAt = (long)seg.Seq - (long)flowBuf.BaseSeq;
					if (fbAt < 0 || fbAt + seg.Payload.Length > flowBuf.Len || !SameSpan(seg.Payload, 0, flowBuf.Buf, (int)fbAt, seg.Payload.Length))
					{
						fb811Ok = false;
						break;
					}
					for (int q2 = 0; q2 < seg.Payload.Length; q2++)
					{
						if (fbCovered[(int)fbAt + q2])
						{
							fb811Ok = false;
							break;
						}
						fbCovered[(int)fbAt + q2] = true;
						fbCount++;
					}
					if (!fb811Ok)
					{
						break;
					}
				}
				if (fbCount != flowBuf.Len)
				{
					fb811Ok = false;
				}
			}
			if (!fb811Ok)
			{
				num++;
				stringBuilder.AppendLine("FAIL from-buffer 8-11: 8=" + f8 + "/" + n8 + ", 9=" + f9 + "/" + n9 + ", 10=" + f10 + "/" + n10 + ", 11=" + f11 + "/" + n11 + " (настоящие сегменты должны покрывать ClientHello без дыр и наложений)");
			}
			else
			{
				stringBuilder.AppendLine("ok   from-buffer 8-11: 8 — " + n8 + " сегм., 9 — " + n9 + ", 10 — " + n10 + ", 11 — " + n11 + "; настоящие сегменты покрывают ClientHello без дыр");
			}
			if (!f13 || fakes13 != FakeRepeats || !f14 || fakes14 != FakeRepeats || !fake14ok || !f15 || fakes15 != 8 || !fake15ok || !f16 || fakes16 != 2)
			{
				num++;
				stringBuilder.AppendLine("FAIL from-buffer 13-16: 13=" + f13 + "/" + fakes13 + ", 14=" + f14 + "/" + fakes14 + ", 15=" + f15 + "/" + fakes15 + ", 16=" + f16 + "/" + fakes16);
			}
			else
			{
				stringBuilder.AppendLine("ok   from-buffer 13-16: склейка ClientHello обслуживает все четыре приёма");
			}
			List<TestSeg> real13 = new List<TestSeg>();
			foreach (TestSeg seg in sink13)
			{
				if (!seg.TsBroken)
				{
					real13.Add(seg);
				}
			}
			List<TestSeg> real14 = new List<TestSeg>();
			foreach (TestSeg seg in sink14)
			{
				if (!seg.TsBroken)
				{
					real14.Add(seg);
				}
			}
			List<TestSeg> real15 = new List<TestSeg>();
			foreach (TestSeg seg in sink15)
			{
				if (!seg.TsBroken)
				{
					real15.Add(seg);
				}
			}
			List<TestSeg> real16 = new List<TestSeg>();
			foreach (TestSeg seg in sink16)
			{
				if (!seg.TsBroken)
				{
					real16.Add(seg);
				}
			}
			int fbOff;
			int fbNlen;
			FindSniPos(array, 0, array.Length, out fbOff, out fbNlen);
			int fbTail = array.Length / 2;
			if (fbNlen > 4)
			{
				int pTail2 = fbOff + fbNlen + 32;
				if (pTail2 > 2 && pTail2 < array.Length - 8)
				{
					fbTail = pTail2;
				}
			}
			int fbMid = array.Length / 2;
			if (fbNlen > 4)
			{
				int pMid2 = fbOff + fbNlen / 2;
				if (pMid2 > 2 && pMid2 < array.Length - 8)
				{
					fbMid = pMid2;
				}
			}
			uint baseQ = SeqOf(array2, num7);
			bool realOk = true;
			if (real13.Count != 3 || real13[0].Seq != baseQ + (uint)fbTail || real13[0].Payload.Length != array.Length - fbTail ||
				!SameSpan(real13[0].Payload, 0, array, fbTail, array.Length - fbTail) ||
				real13[1].Seq != baseQ + 1u || real13[1].Payload.Length != fbTail - 1 || !SameSpan(real13[1].Payload, 0, array, 1, fbTail - 1) ||
				real13[2].Seq != baseQ || real13[2].Payload.Length != 1 || real13[2].Payload[0] != array[0])
			{
				realOk = false;
			}
			if (real14.Count != 3 || real14[0].Seq != baseQ + (uint)fbMid || real14[0].Payload.Length != array.Length - fbMid ||
				!SameSpan(real14[0].Payload, 0, array, fbMid, array.Length - fbMid) ||
				real14[1].Seq != baseQ + 1u || real14[1].Payload.Length != fbMid - 1 || !SameSpan(real14[1].Payload, 0, array, 1, fbMid - 1) ||
				real14[2].Seq != baseQ || real14[2].Payload.Length != 1 || real14[2].Payload[0] != array[0])
			{
				realOk = false;
			}
			if (real15.Count != 2 || real15[0].Seq != baseQ - 664u || real15[0].Payload.Length != 665 ||
				!SameSpan(real15[0].Payload, 0, _googlePattern, 0, 664) || real15[0].Payload[664] != array[0] ||
				real15[1].Seq != baseQ + 1u || real15[1].Payload.Length != array.Length - 1 || !SameSpan(real15[1].Payload, 0, array, 1, array.Length - 1))
			{
				realOk = false;
			}
			int fbMidPos = fbOff + fbNlen / 2;
			if (real16.Count != 4 || real16[0].Seq != baseQ || real16[0].Payload.Length != fbOff || !SameSpan(real16[0].Payload, 0, array, 0, fbOff) ||
				real16[1].Seq != baseQ + (uint)fbOff || real16[1].Payload.Length != fbMidPos - fbOff || !SameSpan(real16[1].Payload, 0, array, fbOff, fbMidPos - fbOff) ||
				real16[2].Seq != baseQ + (uint)fbMidPos || real16[2].Payload.Length != fbOff + fbNlen - fbMidPos || !SameSpan(real16[2].Payload, 0, array, fbMidPos, fbOff + fbNlen - fbMidPos) ||
				real16[3].Seq != baseQ + (uint)(fbOff + fbNlen) || real16[3].Payload.Length != array.Length - fbOff - fbNlen || !SameSpan(real16[3].Payload, 0, array, fbOff + fbNlen, array.Length - fbOff - fbNlen))
			{
				realOk = false;
			}
			if (!realOk)
			{
				num++;
				stringBuilder.AppendLine("FAIL from-buffer 13-16 real: 13=" + real13.Count + ", 14=" + real14.Count + ", 15=" + real15.Count + ", 16=" + real16.Count);
			}
			else
			{
				stringBuilder.AppendLine("ok   from-buffer 13-16 real: настоящие сегменты покрывают ClientHello без дыр");
			}
			int offL;
			int nlenL;
			FindSniPos(array, 0, array.Length, out offL, out nlenL);
			int tailPos = array.Length / 2;
			if (nlenL > 4)
			{
				int pTail = offL + nlenL + 32;
				if (pTail > 2 && pTail < array.Length - 8)
				{
					tailPos = pTail;
				}
			}
			_testSink = new List<TestSeg>();
			bool longOk = SendLongDisorder(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSinkLong = _testSink;
			_testSink = null;
			int longFakes = 0;
			foreach (TestSeg seg in testSinkLong)
			{
				if (seg.TsBroken)
				{
					longFakes++;
				}
			}
			if (!longOk || testSinkLong.Count != 5 || longFakes != 2 || testSinkLong[2].Seq != (uint)(1 + tailPos) || testSinkLong[2].Payload.Length != array.Length - tailPos ||
				testSinkLong[3].Seq != 2 || testSinkLong[3].Payload.Length != tailPos - 1 || testSinkLong[4].Seq != 1 || testSinkLong[4].Payload.Length != 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL long-dis: хвост " + tailPos + ", сегментов " + testSinkLong.Count + ", подделок " + longFakes);
			}
			else
			{
				stringBuilder.AppendLine("ok   long-dis: 2 подделки, хвост с " + tailPos + " (SNI+" + (tailPos - (offL + nlenL)) + "), середина [1.." + tailPos + "), первый байт");
			}
			int fgdMid = array.Length / 2;
			if (nlenL > 4)
			{
				int pMid = offL + nlenL / 2;
				if (pMid > 2 && pMid < array.Length - 8)
				{
					fgdMid = pMid;
				}
			}
			_testSink = new List<TestSeg>();
			bool fgdOk = SendFakeGoogleDisorder(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSinkFgd = _testSink;
			_testSink = null;
			int fgdFakes = 0;
			int fgdGoogle = 0;
			foreach (TestSeg seg in testSinkFgd)
			{
				if (seg.TsBroken)
				{
					fgdFakes++;
					if (seg.Payload.Length == _googlePattern.Length && SameSpan(seg.Payload, 0, _googlePattern, 0, _googlePattern.Length))
					{
						fgdGoogle++;
					}
				}
			}
			if (!fgdOk || testSinkFgd.Count != 5 || fgdFakes != 2 || fgdGoogle != 2 || testSinkFgd[2].Seq != (uint)(1 + fgdMid) || testSinkFgd[2].Payload.Length != array.Length - fgdMid ||
				testSinkFgd[3].Seq != 2 || testSinkFgd[3].Payload.Length != fgdMid - 1 || testSinkFgd[4].Seq != 1 || testSinkFgd[4].Payload.Length != 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL fake-google-dis: сегментов " + testSinkFgd.Count + ", подделок " + fgdFakes + ", середина " + fgdMid);
			}
			else
			{
				stringBuilder.AppendLine("ok   fake-google-dis: 2 подделки www.google.com (" + _googlePattern.Length + " б), середина " + fgdMid + ", 3 настоящих сегмента");
			}
			_testSink = new List<TestSeg>();
			bool fgsOk = SendFakeGoogleSplit(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSinkFgs = _testSink;
			_testSink = null;
			int fgsFakes = 0;
			int fgsBad = 0;
			TestSeg fgsOvl = null;
			foreach (TestSeg seg in testSinkFgs)
			{
				if (seg.TsBroken)
				{
					fgsFakes++;
					if (seg.Payload.Length != _googlePattern.Length || !SameSpan(seg.Payload, 0, _googlePattern, 0, _googlePattern.Length))
					{
						fgsBad++;
					}
				}
				else if (seg.Seq == unchecked((uint)(1 - 664)))
				{
					fgsOvl = seg;
				}
			}
			if (!fgsOk || fgsFakes != 8 || fgsBad != 0 || fgsOvl == null || fgsOvl.Payload.Length != 665 || !SameSpan(fgsOvl.Payload, 0, _googlePattern, 0, 664) || fgsOvl.Payload[664] != array2[num7 + num8] || testSinkFgs[testSinkFgs.Count - 1].Seq != 2)
			{
				num++;
				stringBuilder.AppendLine("FAIL fake-google-split: подделок " + fgsFakes + ", перекрытие " + (fgsOvl == null ? "нет" : fgsOvl.Payload.Length.ToString()));
			}
			else
			{
				stringBuilder.AppendLine("ok   fake-google-split: 8 подделок www.google.com, перекрытие S-664 с 664 б шаблона, остаток S+1");
			}			_testSink = new List<TestSeg>();
			bool flag4 = SendMultiSplit(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink2 = _testSink;
			_testSink = null;
			uint num11 = 4294966633u;
			TestSeg testSeg = null;
			TestSeg testSeg2 = null;
			int num12 = 0;
			foreach (TestSeg item in testSink2)
			{
				if (item.Seq == num11)
				{
					testSeg = item;
				}
				if (item.Seq == 2)
				{
					testSeg2 = item;
				}
				if (item.TsBroken)
				{
					num12++;
				}
			}
			if (!flag4)
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: не собрался");
			}
			else if (testSeg == null)
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: нет перекрытия на seq S-664");
			}
			else if (testSeg2 == null)
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: нет остатка на seq S+1");
			}
			else if (num12 < 8)
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: подделок с испорченным TS " + num12);
			}
			else if (testSeg.Payload.Length != 665)
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: длина перекрытия " + testSeg.Payload.Length);
			}
			else if (testSeg.Payload[664] != array2[num7 + num8])
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: в перекрытии не первый байт ClientHello");
			}
			else if (testSeg2.Payload.Length != array.Length - 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: остаток " + testSeg2.Payload.Length + " байт вместо " + (array.Length - 1));
			}
			else if (!SameSpan(testSeg2.Payload, 0, array2, num7 + num8 + 1, array.Length - 1))
			{
				num++;
				stringBuilder.AppendLine("FAIL msplit: остаток не совпал с ClientHello[1..]");
			}
			else
			{
				stringBuilder.AppendLine("ok   msplit: сегментов " + testSink2.Count + ", 8 подделок с испорченным TS, перекрытие S-664 (+1 байт ClientHello), остаток S+1 (" + (array.Length - 1) + " б)");
			}
			_testSink = new List<TestSeg>();
			bool flag5 = SendAlt6Split(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink3 = _testSink;
			_testSink = null;
			uint num13 = 4294966616u;
			TestSeg testSeg3 = null;
			TestSeg testSeg4 = null;
			int num14 = 0;
			foreach (TestSeg item2 in testSink3)
			{
				if (item2.Seq == num13)
				{
					testSeg3 = item2;
				}
				if (item2.Seq == 2)
				{
					testSeg4 = item2;
				}
				if (item2.TsBroken)
				{
					num14++;
				}
			}
			if (!flag5)
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: не собрался");
			}
			else if (num14 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: отдельных подделок " + num14 + " (в ALT6 их нет)");
			}
			else if (testSink3.Count != 2)
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: сегментов " + testSink3.Count + " (ожидалось 2)");
			}
			else if (testSeg3 == null)
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: нет перекрытия на seq S-681");
			}
			else if (testSeg4 == null)
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: нет остатка на seq S+1");
			}
			else if (testSeg3.Payload.Length != 682)
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: длина перекрытия " + testSeg3.Payload.Length);
			}
			else if (testSeg3.Payload[681] != array2[num7 + num8])
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: в перекрытии не первый байт ClientHello");
			}
			else if (!SameSpan(testSeg4.Payload, 0, array2, num7 + num8 + 1, array.Length - 1))
			{
				num++;
				stringBuilder.AppendLine("FAIL alt6: остаток не совпал с ClientHello[1..]");
			}
			else
			{
				stringBuilder.AppendLine("ok   alt6: 2 сегмента без подделок, перекрытие S-681 (+1 байт ClientHello), остаток S+1 (" + (array.Length - 1) + " б)");
			}
			_testSink = new List<TestSeg>();
			bool flag6 = SendMultiDisorder(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink4 = _testSink;
			_testSink = null;
			int num15 = array.Length / 2;
			int off2;
			int nlen2;
			if (FindSniPos(array, 0, array.Length, out off2, out nlen2) && nlen2 > 4)
			{
				int num16 = off2 + nlen2 / 2;
				if (num16 > 2 && num16 < array.Length - 8)
				{
					num15 = num16;
				}
			}
			int num17 = 0;
			bool[] array3 = new bool[array.Length];
			bool flag7 = true;
			foreach (TestSeg item3 in testSink4)
			{
				if (item3.TsBroken)
				{
					num17++;
					continue;
				}
				int num18 = (int)(item3.Seq - 1);
				if (num18 < 0 || num18 + item3.Payload.Length > array.Length)
				{
					flag7 = false;
					break;
				}
				for (int j = 0; j < item3.Payload.Length; j++)
				{
					if (array3[num18 + j] || item3.Payload[j] != array[num18 + j])
					{
						flag7 = false;
					}
					array3[num18 + j] = true;
				}
			}
			int num19 = 0;
			for (int k = 0; k < array3.Length; k++)
			{
				if (!array3[k])
				{
					num19++;
				}
			}
			List<TestSeg> list = new List<TestSeg>();
			bool flag8 = true;
			foreach (TestSeg item4 in testSink4)
			{
				if (!item4.TsBroken)
				{
					list.Add(item4);
					if (item4.BuiltLen != num7 + num8 + item4.Payload.Length || item4.Ttl != array2[8] || !item4.IpSumOk)
					{
						flag8 = false;
					}
				}
			}
			if (!flag6)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: не собрался");
			}
			else if (num17 != FakeRepeats)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: подделок " + num17 + " (ожидалось " + FakeRepeats + ")");
			}
			else if (testSink4.Count != FakeRepeats + ((num15 > 2) ? 3 : 2))
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: сегментов " + testSink4.Count);
			}
			else if (testSink4[0].Seq != 4294957297u || testSink4[1].Seq != 4294947297u)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: badseq " + testSink4[0].Seq + "/" + testSink4[1].Seq + " (ожидалось S-10000, S-20000)");
			}
			else if (!testSink4[0].IpSumOk || !testSink4[1].IpSumOk)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: у подделок неверная IP-сумма");
			}
			else if (testSink4[0].BuiltLen <= num7 + num8)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: подделка собралась пустой");
			}
			else if (!flag8)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: длина/TTL/сумма настоящего сегмента");
			}
			else if (list.Count != ((num15 > 2) ? 3 : 2))
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: настоящих частей " + list.Count);
			}
			else if (list[0].Seq != (uint)(1 + num15) || list[1].Seq != 2)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: порядок настоящих частей " + list[0].Seq + "/" + list[1].Seq + " (ожидалось S+" + num15 + ", S+1)");
			}
			else if (!flag7 || num19 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: настоящие части не совпали с ClientHello (дыр " + num19 + ")");
			}
			else if (testSink4[testSink4.Count - 1].Seq != 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL multiDis: последним идёт seq " + testSink4[testSink4.Count - 1].Seq + " (ожидался S)");
			}
			else
			{
				stringBuilder.AppendLine("ok   multiDis: " + testSink4.Count + " сегментов, badseq S-10000/S-20000, настоящие части покрывают ClientHello без дыр (S+" + num15 + " → S+1 → S)");
			}
			int num20 = array.Length / 2;
			int off3;
			int nlen3;
			if (FindSniPos(array, 0, array.Length, out off3, out nlen3) && nlen3 > 4)
			{
				int num21 = off3 + nlen3 / 2;
				if (num21 > 2 && num21 < array.Length - 8)
				{
					num20 = num21;
				}
			}
			_testSink = new List<TestSeg>();
			bool flag9 = SendSdMultiDisorder(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink5 = _testSink;
			_testSink = null;
			int num22 = 0;
			bool[] array4 = new bool[array.Length];
			bool flag10 = true;
			foreach (TestSeg item5 in testSink5)
			{
				if (item5.TsBroken)
				{
					num22++;
					continue;
				}
				int num23 = (int)(item5.Seq - 1);
				if (num23 < 0 || num23 + item5.Payload.Length > array.Length)
				{
					flag10 = false;
					break;
				}
				for (int l = 0; l < item5.Payload.Length; l++)
				{
					if (array4[num23 + l] || item5.Payload[l] != array[num23 + l])
					{
						flag10 = false;
					}
					array4[num23 + l] = true;
				}
			}
			int num24 = 0;
			for (int m = 0; m < array4.Length; m++)
			{
				if (!array4[m])
				{
					num24++;
				}
			}
			if (!flag9)
			{
				num++;
				stringBuilder.AppendLine("FAIL multidisorder: не собрался");
			}
			else if (num22 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL multidisorder: подделки " + num22 + " (их быть не должно)");
			}
			else if (testSink5.Count != ((num20 > 2) ? 3 : 2))
			{
				num++;
				stringBuilder.AppendLine("FAIL multidisorder: сегментов " + testSink5.Count);
			}
			else if (testSink5[0].Seq != (uint)(1 + num20))
			{
				num++;
				stringBuilder.AppendLine("FAIL multidisorder: первой идёт S+" + (testSink5[0].Seq - 1) + " (ожидалось S+" + num20 + ")");
			}
			else if (!flag10 || num24 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL multidisorder: покрытие ClientHello (дыр " + num24 + ")");
			}
			else
			{
				stringBuilder.AppendLine("ok   multidisorder: " + testSink5.Count + " сегмента без подделок, обратный порядок, ClientHello без дыр");
			}
			_testSink = new List<TestSeg>();
			bool flag11 = SendSplitPos(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink6 = _testSink;
			_testSink = null;
			bool[] array5 = new bool[array.Length];
			bool flag12 = true;
			foreach (TestSeg item6 in testSink6)
			{
				int num25 = (int)(item6.Seq - 1);
				if (num25 < 0 || num25 + item6.Payload.Length > array.Length)
				{
					flag12 = false;
					break;
				}
				for (int n = 0; n < item6.Payload.Length; n++)
				{
					if (array5[num25 + n] || item6.Payload[n] != array[num25 + n])
					{
						flag12 = false;
					}
					array5[num25 + n] = true;
				}
			}
			int num26 = 0;
			for (int num27 = 0; num27 < array5.Length; num27++)
			{
				if (!array5[num27])
				{
					num26++;
				}
			}
			long num28 = 1L;
			bool flag13 = true;
			foreach (TestSeg item7 in testSink6)
			{
				if (item7.Seq < num28)
				{
					flag13 = false;
				}
				num28 = item7.Seq;
			}
			if (!flag11)
			{
				num++;
				stringBuilder.AppendLine("FAIL split-pos: не собрался");
			}
			else if (!flag12 || num26 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL split-pos: покрытие ClientHello (дыр " + num26 + ")");
			}
			else if (!flag13)
			{
				num++;
				stringBuilder.AppendLine("FAIL split-pos: части идут не по порядку");
			}
			else
			{
				stringBuilder.AppendLine("ok   split-pos 1,midsld,midsld+2: " + testSink6.Count + " сегмента по порядку, без дыр");
			}
			_testSink = new List<TestSeg>();
			bool flag14 = SendFakeDsMod(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink7 = _testSink;
			_testSink = null;
			int num29 = 0;
			int num30 = 0;
			foreach (TestSeg item8 in testSink7)
			{
				if (item8.TsBroken)
				{
					num29++;
				}
				else
				{
					num30++;
				}
			}
			if (!flag14)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakedsplit tls mod: не собрался");
			}
			else if (num29 != 4 || num30 != 2)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakedsplit tls mod: подделок " + num29 + ", настоящих " + num30);
			}
			else
			{
				stringBuilder.AppendLine("ok   fakedsplit (tls mod): 4 подделки из настоящих байт и 2 настоящие части");
			}
			_testSink = new List<TestSeg>();
			Flow flow = new Flow();
			flow.Buf = array;
			flow.Len = array.Length;
			flow.BaseSeq = 1u;
			flow.Mss = 1400;
			CustomStrategy customStrategy = new CustomStrategy();
			customStrategy.Id = 100;
			customStrategy.Cuts = "1,mid";
			customStrategy.Fakes = 2;
			customStrategy.Ovl = 0;
			customStrategy.Pat = 0;
			customStrategy.Reverse = true;
			customStrategy.Fool = 1;
			CustomStrategy spec = customStrategy;
			bool flag15 = SendCustomFromBuffer(flow, array2, addr, num7, num7 + num8, spec);
			List<TestSeg> testSink8 = _testSink;
			_testSink = null;
			int num31 = 0;
			int num32 = 0;
			bool[] array6 = new bool[array.Length];
			bool flag16 = true;
			long num33 = -1L;
			bool flag17 = true;
			foreach (TestSeg item9 in testSink8)
			{
				if (item9.TsBroken)
				{
					num31++;
					continue;
				}
				num32++;
				int num34 = (int)(item9.Seq - 1);
				if (num34 < 0 || num34 + item9.Payload.Length > array.Length)
				{
					flag16 = false;
					continue;
				}
				for (int num35 = 0; num35 < item9.Payload.Length; num35++)
				{
					array6[num34 + num35] = true;
					if (array[num34 + num35] != item9.Payload[num35])
					{
						flag16 = false;
					}
				}
				if (num33 >= 0 && item9.Seq > num33)
				{
					flag17 = false;
				}
				num33 = item9.Seq;
			}
			int num36 = 0;
			for (int num37 = 0; num37 < array.Length; num37++)
			{
				if (!array6[num37])
				{
					num36++;
				}
			}
			if (!flag15)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя: не собралась");
			}
			else if (num31 != 2)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя: подделок " + num31 + " (ожидалось 2)");
			}
			else if (num32 < 2)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя: настоящих частей " + num32);
			}
			else if (!flag16 || num36 > 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя: части не совпали с ClientHello (дыр " + num36 + ")");
			}
			else if (!flag17)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя: не обратный порядок");
			}
			else
			{
				stringBuilder.AppendLine("ok   своя стратегия: 2 подделки, " + num32 + " части без дыр, обратный порядок");
			}
			string dirOverride = CustomStrategies.DirOverride;
			string text3 = Path.Combine(Path.GetTempPath(), "zo-cs-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			try
			{
				Directory.CreateDirectory(text3);
				CustomStrategies.DirOverride = text3;
				CustomStrategy st;
				bool flag18 = CustomStrategy.TryParse("101|1,mid|2|681|2|1|3|x|2026-01-01|1", out st) && st.Id == 101 && st.Ovl == 681 && st.Reverse && st.Fool == 3;
				bool flag19 = !CustomStrategy.TryParse("99|1|2|0|0|0|1", out st) && !CustomStrategy.TryParse("101|1,mid|9|681|2|1|3", out st);
				CustomStrategies.Reload();
				CustomStrategy customStrategy2 = new CustomStrategy();
				customStrategy2.Cuts = "1";
				customStrategy2.Fakes = 1;
				customStrategy2.Ovl = 0;
				customStrategy2.Pat = 0;
				customStrategy2.Fool = 1;
				int num38 = CustomStrategies.Register(customStrategy2);
				CustomStrategy customStrategy3 = new CustomStrategy();
				customStrategy3.Cuts = "1";
				customStrategy3.Fakes = 1;
				customStrategy3.Ovl = 0;
				customStrategy3.Pat = 0;
				customStrategy3.Fool = 1;
				int num39 = CustomStrategies.Register(customStrategy3);
				CustomStrategy customStrategy4 = new CustomStrategy();
				customStrategy4.Cuts = "1,mid";
				customStrategy4.Fakes = 2;
				customStrategy4.Ovl = 681;
				customStrategy4.Pat = 2;
				customStrategy4.Reverse = true;
				customStrategy4.Fool = 3;
				int num40 = CustomStrategies.Register(customStrategy4);
				int count2 = CustomStrategies.Generate(5).Count;
				CustomStrategies.SetResult(num40, "example.org", false);
				bool flag20 = CustomStrategies.DropUnverified(num38) && !CustomStrategies.Exists(num38);
				if (!flag18)
				{
					num++;
					stringBuilder.AppendLine("FAIL реестр: строка своей стратегии не разобралась");
				}
				else if (!flag19)
				{
					num++;
					stringBuilder.AppendLine("FAIL реестр: мусор принят как стратегия");
				}
				else if (num38 < 100 || num39 != num38)
				{
					num++;
					stringBuilder.AppendLine("FAIL реестр: дубль получил новый id");
				}
				else if (!flag20)
				{
					num++;
					stringBuilder.AppendLine("FAIL реестр: DropUnverified не убрал неподтверждённую стратегию");
				}
				else if (num40 < 100 || CustomStrategies.Exists(num40))
				{
					num++;
					stringBuilder.AppendLine("FAIL реестр: непроверенная стратегия не удалилась");
				}
				else if (count2 <= 0)
				{
					num++;
					stringBuilder.AppendLine("FAIL реестр: генератор не выдал вариантов");
				}
				else
				{
					stringBuilder.AppendLine("ok   реестр своих стратегий: разбор, дубль, удаление непроверенной, генератор (" + count2 + ")");
				}
			}
			finally
			{
				CustomStrategies.DirOverride = dirOverride;
				try
				{
					Directory.Delete(text3, true);
				}
				catch
				{
				}
			}
			// Разведка своих стратегий на рабочем хосте: свежий список начинается с формы рабочего
			// «fake+multisplit (seqovl)» (multi-шаблон, ovl 664, 6 подделок, breakTs), а подтверждённая
			// стратегия в обычном списке идёт первой и пропускается в свежем.
			string ownFreshDirPrev = CustomStrategies.DirOverride;
			string ownFreshDir = Path.Combine(Path.GetTempPath(), "zo-cs-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			try
			{
				Directory.CreateDirectory(ownFreshDir);
				CustomStrategies.DirOverride = ownFreshDir;
				CustomStrategies.Reload();
				CustomStrategy[] freshFirst = GenerateFreshCustoms(1);
				bool freshFirstOk = freshFirst.Length == 1 && freshFirst[0].Id == 0 && freshFirst[0].Signature == "1|6|664|1|0|1|0";
				int freshId = freshFirstOk ? CustomStrategies.Register(freshFirst[0]) : -1;
				bool freshMarked = freshId >= 100 && CustomStrategies.SetResult(freshId, "example.org", true);
				CustomStrategy[] freshAgain = GenerateCustoms(1);
				bool freshAgainOk = freshMarked && freshAgain.Length == 1 && freshAgain[0].Id == freshId;
				CustomStrategy[] freshNext = GenerateFreshCustoms(1);
				bool freshNextOk = freshAgainOk && freshNext.Length == 1 && freshNext[0].Id == 0 && freshNext[0].Signature != freshFirst[0].Signature;
				// какие свои стратегии пробовать: готовый приём сработал — только свежие формы; не сработал —
				// сначала подтверждённые свои, затем свежие (хост может быть жив, готовые приёмы не подошли)
				CustomStrategy[] shadowWork = ShadowCandidates(true, 6);
				bool shadowWorkOk = shadowWork.Length > 0;
				foreach (CustomStrategy sc in shadowWork) if (sc.Id != 0 || sc.Verified) shadowWorkOk = false;
				CustomStrategy[] shadowDead = ShadowCandidates(false, 6);
				bool shadowDeadOk = shadowDead.Length >= 2 && shadowDead[0].Id == freshId && shadowDead[0].Verified && shadowDead[1].Id == 0 && !shadowDead[1].Verified;
				// отказ свежей формы на хосте без рабочего приёма её не сжигает: запись убирается, форма снова в генераторе;
				// а записанный отказ (SetResult false) форму из генератора исключает
				CustomStrategy freshDrop = GenerateFreshCustoms(1)[0];
				int freshDropId = CustomStrategies.Register(freshDrop);
				bool freshDropped = CustomStrategies.DropUnverified(freshDropId);
				CustomStrategy[] freshAfterDrop = GenerateFreshCustoms(1);
				bool freshDropOk = freshDropId >= 100 && freshDropped && freshAfterDrop.Length == 1 && freshAfterDrop[0].Signature == freshDrop.Signature;
				CustomStrategy freshBurn = GenerateFreshCustoms(1)[0];
				int freshBurnId = CustomStrategies.Register(freshBurn);
				bool freshBurned = CustomStrategies.SetResult(freshBurnId, "dead.example", false);
				CustomStrategy[] freshAfterBurn = GenerateFreshCustoms(1);
				bool freshBurnOk = freshBurnId >= 100 && freshBurned && !CustomStrategies.HasSignature(freshBurn.Signature) && freshAfterBurn.Length == 1 && freshAfterBurn[0].Signature != freshBurn.Signature;
				// неподтверждённая запись с Id > 0 (осталась после остановки процесса или смены сети) не возвращается
				// генератором ни в обычном списке, ни в свежем — и не может быть списана на хосте без рабочего приёма
				CustomStrategy freshUnreg = GenerateFreshCustoms(1)[0];
				int freshUnregId = CustomStrategies.Register(freshUnreg);
				bool unregInPlain = false;
				foreach (CustomStrategy u in GenerateCustoms(6)) if (u.Id == freshUnregId || u.Signature == freshUnreg.Signature) unregInPlain = true;
				bool unregInFresh = false;
				foreach (CustomStrategy u in GenerateFreshCustoms(6)) if (u.Id == freshUnregId || u.Signature == freshUnreg.Signature) unregInFresh = true;
				bool freshUnregOk = freshUnregId >= 100 && freshUnregId != freshId && !unregInPlain && !unregInFresh;
				if (!freshFirstOk || !freshMarked || !freshAgainOk || !freshNextOk || !shadowWorkOk || !shadowDeadOk || !freshDropOk || !freshBurnOk || !freshUnregOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL свои стратегии: разведка на рабочем хосте (" + freshFirstOk + ", " + freshMarked + ", " + freshAgainOk + ", " + freshNextOk + ", " + shadowWorkOk + ", " + shadowDeadOk + ", " + freshDropOk + ", " + freshBurnOk + ", " + freshUnregOk + ")");
				}
				else
				{
					stringBuilder.AppendLine("ok   свои стратегии: на рабочем хосте генератор пробует свежую форму fake+multisplit (seqovl), подтверждённая первой в обычном списке и пропущена в свежем; на хосте без готового приёма — подтверждённые, затем свежие; отказ без рабочего приёма не сжигает форму");
				}
			}
			finally
			{
				CustomStrategies.DirOverride = ownFreshDirPrev;
				CustomStrategies.Reload();   // ревью DeepSeek 28.12.2026, NIT: не оставлять в Map удалённый freshId
				try
				{
					Directory.Delete(ownFreshDir, true);
				}
				catch
				{
				}
			}
			// Автоподбор: подтверждённые свои стратегии попадают в список кандидатов (VerifiedCustomIds),
			// неподтверждённые и отмеченные неподходящими в этой сети — нет.
			string ownAutoDirPrev = CustomStrategies.DirOverride;
			string ownAutoDir = Path.Combine(Path.GetTempPath(), "zo-cs-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			try
			{
				Directory.CreateDirectory(ownAutoDir);
				CustomStrategies.DirOverride = ownAutoDir;
				CustomStrategies.Reload();
				CustomStrategy ownAutoA = new CustomStrategy();
				ownAutoA.Cuts = "1";
				ownAutoA.Fakes = 1;
				ownAutoA.Fool = 1;
				int ownAutoIdA = CustomStrategies.Register(ownAutoA);
				CustomStrategy ownAutoB = new CustomStrategy();
				ownAutoB.Cuts = "mid";
				ownAutoB.Fakes = 1;
				ownAutoB.Fool = 1;
				int ownAutoIdB = CustomStrategies.Register(ownAutoB);
				bool ownAutoEmpty = ownAutoIdA >= 100 && ownAutoIdB >= 100 && VerifiedCustomIds().Length == 0;
				bool ownAutoMarked = ownAutoIdA >= 100 && CustomStrategies.SetResult(ownAutoIdA, "example.org", true);
				int[] ownAutoList = VerifiedCustomIds();
				bool ownAutoHas = ownAutoMarked && ownAutoList.Length == 1 && ownAutoList[0] == ownAutoIdA;
				// VerifiedIdsForHost — свои, подтверждённые на этом хосте: чужая стратегия
				// (подтверждённая на другом хосте) в них не попадает и отказом в сети не помечается
				int[] ownHostA = CustomStrategies.VerifiedIdsForHost("example.org");
				bool ownHostOnly = ownAutoMarked && ownHostA.Length == 1 && ownHostA[0] == ownAutoIdA
					&& CustomStrategies.VerifiedIdsForHost("EXAMPLE.ORG").Length == 1
					&& CustomStrategies.VerifiedIdsForHost("www.example.org").Length == 0
					&& CustomStrategies.ConfirmedForHost(CustomStrategies.Get(ownAutoIdA), "example.org")
					&& !CustomStrategies.ConfirmedForHost(CustomStrategies.Get(ownAutoIdA), "www.example.org");
				bool ownAutoOther = ownAutoIdB >= 100 && CustomStrategies.SetResult(ownAutoIdB, "other.example", true);
				int[] ownHostAfterB = CustomStrategies.VerifiedIdsForHost("example.org");
				int[] ownOtherB = CustomStrategies.VerifiedIdsForHost("other.example");
				bool ownHostSplit = ownAutoOther && ownHostAfterB.Length == 1 && ownHostAfterB[0] == ownAutoIdA
					&& ownOtherB.Length == 1 && ownOtherB[0] == ownAutoIdB;
				// ShouldRememberFail: проверенная на этом хосте — в tried пишем; проверенная на
				// другом хосте — нет; непроверенная/без списка хостов (старая запись) — пишем; null — нет
				CustomStrategy ownAutoC = new CustomStrategy();
				ownAutoC.Cuts = "1,3";
				ownAutoC.Fakes = 1;
				ownAutoC.Fool = 1;
				int ownAutoIdC = CustomStrategies.Register(ownAutoC);
				bool ownRemember = CustomStrategies.ShouldRememberFail(CustomStrategies.Get(ownAutoIdA), "example.org")
					&& !CustomStrategies.ShouldRememberFail(CustomStrategies.Get(ownAutoIdA), "www.example.org")
					&& ownAutoIdC >= 100 && CustomStrategies.ShouldRememberFail(CustomStrategies.Get(ownAutoIdC), "example.org")
					&& !CustomStrategies.ShouldRememberFail(null, "example.org");
				// кандидаты автоподбора: подтверждённая на example.org (A) попадает в кандидаты
				// www.example.org как семейная, хотя точного подтверждения на поддомене нет
				int[] ownAutoSub = CustomStrategies.AutoTuneCustomIds("www.example.org");
				bool ownAutoSubHas = ownAutoSub.Length == 1 && ownAutoSub[0] == ownAutoIdA;
				// B подтверждена на www.example.org: точный кандидат B идёт первым, затем семейная A
				bool ownAutoBwww = ownAutoOther && CustomStrategies.SetResult(ownAutoIdB, "www.example.org", true);
				int[] ownAutoWww = CustomStrategies.AutoTuneCustomIds("www.example.org");
				bool ownAutoExactFirst = ownAutoBwww && ownAutoWww.Length == 2 && ownAutoWww[0] == ownAutoIdB && ownAutoWww[1] == ownAutoIdA;
				// отказ семейной стратегии на этом хосте (NoteHostFailed): в кандидатах этого хоста
				// её больше нет, у своих хостов и в семейном запасе Failover она остаётся
				string ownHostNet = TricksterEngine.LocalNet ?? "";
				bool ownHostFailedNote = CustomStrategies.NoteHostFailed(ownAutoA.Signature, "www.example.org", ownHostNet)
					&& !CustomStrategies.NoteHostFailed(ownAutoA.Signature, "www.example.org", ownHostNet);
				int[] ownAutoWwwAfter = CustomStrategies.AutoTuneCustomIds("www.example.org");
				int[] ownAutoSubAfter = CustomStrategies.AutoTuneCustomIds("sub.example.org");
				int[] ownAutoExactAfter = CustomStrategies.AutoTuneCustomIds("example.org");
				bool ownHostFailedIs = ownHostFailedNote
					&& CustomStrategies.IsHostFailed(CustomStrategies.Get(ownAutoIdA), "www.example.org")
					&& !CustomStrategies.IsHostFailed(CustomStrategies.Get(ownAutoIdA), "sub.example.org")
					&& !CustomStrategies.IsHostFailed(CustomStrategies.Get(ownAutoIdA), "example.org");
				bool ownHostFailedFilter = ownHostFailedNote && ownHostFailedIs
					&& ownAutoWwwAfter.Length == 1 && ownAutoWwwAfter[0] == ownAutoIdB
					&& ownAutoSubAfter.Length == 2 && ownAutoSubAfter[0] == ownAutoIdA && ownAutoSubAfter[1] == ownAutoIdB
					&& ownAutoExactAfter.Length == 2 && ownAutoExactAfter[0] == ownAutoIdA && ownAutoExactAfter[1] == ownAutoIdB;
				bool ownHostFailedFamily = ownHostFailedNote
					&& System.Array.IndexOf(CustomStrategies.VerifiedFamilyIds("www.example.org"), ownAutoIdA) >= 0;
				// CurrentUsable: встроенный приём (null) годится всегда; своя — если не отказала ни в сети,
				// ни на этом хосте (ревью DeepSeek 28.12.2026)
				bool ownCurrentUsableHost = CustomStrategies.CurrentUsable(null, "www.example.org")
					&& !CustomStrategies.CurrentUsable(CustomStrategies.Get(ownAutoIdA), "www.example.org")
					&& CustomStrategies.CurrentUsable(CustomStrategies.Get(ownAutoIdA), "sub.example.org");
				// Reload очищает отметки хоста; отметка для другой сети текущую сеть не задевает
				CustomStrategies.Reload();
				bool ownHostFailedReload = !CustomStrategies.IsHostFailed(CustomStrategies.Get(ownAutoIdA), "www.example.org")
					&& CustomStrategies.AutoTuneCustomIds("www.example.org").Length == 2;
				CustomStrategies.NoteHostFailed(ownAutoA.Signature, "www.example.org", ownHostNet + "-other");
				bool ownHostFailedOtherNet = !CustomStrategies.IsHostFailed(CustomStrategies.Get(ownAutoIdA), "www.example.org")
					&& CustomStrategies.AutoTuneCustomIds("www.example.org").Length == 2;
				bool ownAutoFailed = ownAutoMarked && CustomStrategies.NoteFailed(ownAutoA.Signature)
					&& VerifiedCustomIds().Length == 1 && VerifiedCustomIds()[0] == ownAutoIdB
					&& CustomStrategies.VerifiedIdsForHost("example.org").Length == 0
					&& CustomStrategies.VerifiedIdsForHost("other.example").Length == 1;
				bool ownCurrentUsableNet = !CustomStrategies.CurrentUsable(CustomStrategies.Get(ownAutoIdA), "sub.example.org")
					&& !CustomStrategies.CurrentUsable(CustomStrategies.Get(ownAutoIdA), "example.org");
				if (!ownAutoEmpty)
				{
					num++;
					stringBuilder.AppendLine("FAIL автоподбор: неподтверждённая своя стратегия попала в кандидаты");
				}
				else if (!ownAutoHas)
				{
					num++;
					stringBuilder.AppendLine("FAIL автоподбор: подтверждённая своя стратегия не попала в кандидаты");
				}
				else if (!ownHostOnly || !ownHostSplit)
				{
					num++;
					stringBuilder.AppendLine("FAIL автоподбор: кандидаты хоста не отделены от стратегий других хостов");
				}
				else if (!ownRemember || !ownAutoSubHas || !ownAutoExactFirst)
				{
					num++;
					stringBuilder.AppendLine("FAIL автоподбор: отказ чужой/непроверенной своей или семейный кандидат в автоподборе считаются неверно");
				}
				else if (!ownHostFailedFilter || !ownHostFailedFamily || !ownHostFailedReload || !ownHostFailedOtherNet)
				{
					num++;
					stringBuilder.AppendLine("FAIL автоподбор: отказ семейной своей на хосте не исключает её из кандидатов хоста или задевает чужие хосты");
				}
				else if (!ownCurrentUsableHost || !ownCurrentUsableNet)
				{
					num++;
					stringBuilder.AppendLine("FAIL автоподбор: CurrentUsable считает отказ в сети или на хосте неверно");
				}
				else if (!ownAutoFailed)
				{
					num++;
					stringBuilder.AppendLine("FAIL автоподбор: своя стратегия, не подошедшая в сети, осталась в кандидатах");
				}
				else
				{
					stringBuilder.AppendLine("ok   автоподбор: свои в кандидатах (сначала подтверждённые на хосте, затем семейные), отказы в сети исключены, отказ чужого хоста не запоминается");
				}
			}
			finally
			{
				CustomStrategies.DirOverride = ownAutoDirPrev;
				CustomStrategies.Reload();
				try
				{
					Directory.Delete(ownAutoDir, true);
				}
				catch
				{
				}
			}
			// Свои стратегии: новые параметры подделки (ts_up, TTL, MD5, badsum, ack_drop, сдвиг seq),
			// шаблон без перекрытия, разрез mid-N и память неподходящих подписей в этой сети.
			_testSink = new List<TestSeg>();
			byte[] ownOrig = (byte[])array2.Clone();
			EmitOpts ownOptsA = new EmitOpts();
			ownOptsA.TsUp = true;
			ownOptsA.Ttl = 7;
			ownOptsA.Md5 = true;
			ownOptsA.AckDrop = 66000;
			ownOptsA.BadSeqDelta = -10000;
			ownOptsA.Manual = true;
			byte[] ownPay = new byte[] { 1, 2, 3, 4 };
			bool ownOkA = EmitRaw(array2, num7, num7 + num8, ownPay, 1000u, addr, ownOptsA);
			EmitOpts ownOptsB = new EmitOpts();
			ownOptsB.BreakTs = true;
			ownOptsB.BadSum = true;
			ownOptsB.Manual = true;
			bool ownOkB = EmitRaw(array2, num7, num7 + num8, ownPay, 1000u, addr, ownOptsB);
			List<TestSeg> ownSink = _testSink;
			_testSink = null;
			bool ownSegA = false;
			bool ownSegB = false;
			bool ownAckOk = false;
			uint ownAck = 0u;
			if (ownOkA && ownOkB && ownSink != null && ownSink.Count == 2)
			{
				ownSegA = ownSink[0].TsBroken && ownSink[0].TsVal == uint.MaxValue && ownSink[0].Ttl == 7 && ownSink[0].Md5 && !ownSink[0].BadSum && ownSink[0].TcpSumOk && ownSink[0].Seq == unchecked((uint)(1000 + (-10000)));
				ownSegB = ownSink[1].TsBroken && ownSink[1].Ttl == array2[8] && !ownSink[1].Md5 && ownSink[1].BadSum && !ownSink[1].TcpSumOk && ownSink[1].IpSumOk;
				ownAck = (uint)((ownSink[0].Raw[num7 + 8] << 24) | (ownSink[0].Raw[num7 + 9] << 16) | (ownSink[0].Raw[num7 + 10] << 8) | ownSink[0].Raw[num7 + 11]);
				ownAckOk = ownAck == unchecked((uint)(0 - 66000));
			}
			_testSink = new List<TestSeg>();
			Flow ownFlow = new Flow();
			ownFlow.Buf = array;
			ownFlow.Len = array.Length;
			ownFlow.BaseSeq = 1u;
			ownFlow.Mss = 1400;
			CustomStrategy ownSpec = new CustomStrategy();
			ownSpec.Cuts = "1,mid-4";
			ownSpec.Fakes = 1;
			ownSpec.Ovl = 0;
			ownSpec.Pat = 2;
			ownSpec.Reverse = false;
			ownSpec.Fool = 8 | 4;
			ownSpec.Ttl = 5;
			bool ownOkC = SendCustomFromBuffer(ownFlow, array2, addr, num7, num7 + num8, ownSpec);
			List<TestSeg> ownSinkC = _testSink;
			_testSink = null;
			bool ownSegC = ownOkC && ownSinkC != null && ownSinkC.Count >= 3;
			if (ownSegC)
			{
				TestSeg ownFake = ownSinkC[0];
				byte[] ownPat = ((_googlePattern != null && _googlePattern.Length > 0) ? _googlePattern : null);
				ownSegC = ownFake.TsBroken && ownFake.TsVal == uint.MaxValue && ownFake.Ttl == 5 && ownFake.BadSum && !ownFake.TcpSumOk && ownFake.IpSumOk && ownPat != null && ownFake.Payload.Length == Math.Min(ownPat.Length, 664) && SameSpan(ownFake.Payload, 0, ownPat, 0, ownFake.Payload.Length);
				int ownReal = 0;
				for (int ownI = 1; ownI < ownSinkC.Count; ownI++)
				{
					TestSeg ownPart = ownSinkC[ownI];
					if (ownPart.TsBroken) ownSegC = false;
					ownReal += ownPart.Payload.Length;
					if (ownPart.Seq < 1u || (int)(ownPart.Seq - 1u) + ownPart.Payload.Length > array.Length) ownSegC = false;
				}
				ownSegC = ownSegC && ownReal == array.Length;
			}
			// Подделка без смены TS (только TTL) — всё равно подделка: не считается настоящим payload.
			// Запрошенный Fool&16 MD5 вставляется и при выключенной глобальной настройке; если MD5 не
			// влезает (TCP-заголовок 44 б) — своя стратегия отклоняется, а не шлётся без MD5.
			bool md5PrevOwn = Md5SigFoolingSetting;
			Md5SigFoolingSetting = false;
			long ownEmitBefore = _emitCount;
			long ownPayloadBefore = _payloadEmits;
			_testSink = new List<TestSeg>();
			CustomStrategy ownTtl = new CustomStrategy();
			ownTtl.Cuts = "1";
			ownTtl.Fakes = 1;
			ownTtl.Fool = 0;
			ownTtl.Ttl = 15;
			bool ownOkD = SendCustomFromBuffer(ownFlow, array2, addr, num7, num7 + num8, ownTtl);
			List<TestSeg> ownSinkD = _testSink;
			long ownEmitD = _emitCount - ownEmitBefore;
			long ownPayloadD = _payloadEmits - ownPayloadBefore;
			_testSink = new List<TestSeg>();
			CustomStrategy ownMd5Spec = new CustomStrategy();
			ownMd5Spec.Cuts = "1";
			ownMd5Spec.Fakes = 1;
			ownMd5Spec.Fool = 16;
			bool ownOkE = SendCustomFromBuffer(ownFlow, array2, addr, num7, num7 + num8, ownMd5Spec);
			List<TestSeg> ownSinkE = _testSink;
			_testSink = new List<TestSeg>();
			byte[] ownBadHdr = new byte[num7 + 44 + 16];
			Buffer.BlockCopy(array2, 0, ownBadHdr, 0, num7 + 20);
			ownBadHdr[num7 + 12] = (byte)(0xB0 | (ownBadHdr[num7 + 12] & 0xF));
			bool ownOkF = SendCustomFromBuffer(ownFlow, ownBadHdr, addr, num7, num7 + 44, ownMd5Spec);
			int ownSinkF = (_testSink != null) ? _testSink.Count : 0;
			_testSink = null;
			Md5SigFoolingSetting = md5PrevOwn;
			bool ownTtlFakeOk = ownOkD && ownSinkD != null && ownSinkD.Count >= 2 && ownSinkD[0].Ttl == 15 && !ownSinkD[0].TsBroken && ownEmitD == ownSinkD.Count && ownPayloadD == ownSinkD.Count - 1;
			bool ownMd5Ok = ownOkE && ownSinkE != null && ownSinkE.Count >= 2 && ownSinkE[0].Md5 && !ownOkF && ownSinkF == 0;
			string ownDirPrev = CustomStrategies.DirOverride;
			string ownDir = Path.Combine(Path.GetTempPath(), "zo-cs-own-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			bool ownGenHas = false;
			bool ownNoted = false;
			bool ownGenSkip = false;
			bool ownReload = false;
			bool ownGenSkip2 = false;
			bool ownParseNew = false;
			bool ownParseBad = false;
			try
			{
				Directory.CreateDirectory(ownDir);
				CustomStrategies.DirOverride = ownDir;
				CustomStrategies.Reload();
				CustomStrategy ownG = new CustomStrategy();
				ownG.Cuts = "1";
				ownG.Fakes = 2;
				ownG.Ovl = 681;
				ownG.Pat = 2;
				ownG.Reverse = true;
				ownG.Fool = 1;
				string ownSig = ownG.Signature;
				// профиль ownG идёт в генераторе после формы «fake+multisplit (seqovl)» — берём с запасом
				foreach (CustomStrategy ownX in CustomStrategies.Generate(40))
					if (ownX.Signature == ownSig) ownGenHas = true;
				ownNoted = CustomStrategies.NoteFailed(ownSig) && CustomStrategies.IsFailed(ownSig);
				ownGenSkip = true;
				foreach (CustomStrategy ownX in CustomStrategies.Generate(40))
					if (ownX.Signature == ownSig) ownGenSkip = false;
				CustomStrategies.Reload();
				ownReload = CustomStrategies.IsFailed(ownSig);
				ownGenSkip2 = true;
				foreach (CustomStrategy ownX in CustomStrategies.Generate(40))
					if (ownX.Signature == ownSig) ownGenSkip2 = false;
				CustomStrategy ownP;
				ownParseNew = CustomStrategy.TryParse("150|1,mid-4|2|681|2|0|17|8|x|2026-12-28|1", out ownP) && ownP.Id == 150 && ownP.Cuts == "1,mid-4" && ownP.Ttl == 8 && ownP.Fool == 17 && ownP.Ovl == 681 && !ownP.Reverse && ownP.Verified && ownP.Host == "x";
				ownParseBad = !CustomStrategy.TryParse("150|1,mid|2|0|2|0|0|8", out ownP) && !CustomStrategy.TryParse("150|1,mid|1|0|0|0|0|0", out ownP) && !CustomStrategy.TryParse("150|1,mid|1|0|0|0|9|0", out ownP) && !CustomStrategy.TryParse("150|1,mid|1|0|0|0|1|300|h|2026-12-28|0", out ownP);
			}
			finally
			{
				CustomStrategies.DirOverride = ownDirPrev;
				try
				{
					Directory.Delete(ownDir, true);
				}
				catch
				{
				}
			}
			if (!ownSegA || !ownSegB || !ownAckOk)
			{
				num++;
				string ownDbg = (ownSink != null && ownSink.Count == 2) ? (" tsval=" + ownSink[0].TsVal.ToString("X") + " ttl=" + ownSink[0].Ttl + " md5=" + ownSink[0].Md5 + " seq=" + ownSink[0].Seq + " ack=" + ownAck.ToString("X") + " hdr=" + ownSink[0].TcpHeaderLen + " len=" + ownSink[0].Raw.Length + " bad=" + ownSink[0].BadSum + " tcpok=" + ownSink[0].TcpSumOk + " ipok=" + ownSink[0].IpSumOk + " broken=" + ownSink[0].TsBroken) : "";
				stringBuilder.AppendLine("FAIL своя-опции: ts_up/ttl/md5/ack_drop/badsum не применились (" + ownOkA + "/" + ownOkB + ", ts_up=" + ownSegA + ", badsum=" + ownSegB + ", ack=" + ownAckOk + ownDbg + ")");
			}
			else if (!ownSegC)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя-опции: mid-4/шаблон без ovl не собрались (" + ownOkC + ")");
			}
			else if (!ownTtlFakeOk || !ownMd5Ok)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя-опции: TTL-подделка/учёт payload или MD5 (ttl=" + ownTtlFakeOk + ", md5=" + ownMd5Ok + ", segD=" + ((ownSinkD != null) ? ownSinkD.Count : -1) + ", emitD=" + ownEmitD + ", payloadD=" + ownPayloadD + ", okE=" + ownOkE + ", okF=" + ownOkF + ")");
			}
			else if (!ownGenHas || !ownNoted || !ownGenSkip || !ownReload || !ownGenSkip2)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя-опции: память отказов (gen=" + ownGenHas + ", noted=" + ownNoted + ", skip=" + ownGenSkip + ", reload=" + ownReload + "/" + ownGenSkip2 + ")");
			}
			else if (!ownParseNew || !ownParseBad)
			{
				num++;
				stringBuilder.AppendLine("FAIL своя-опции: разбор новых полей (" + ownParseNew + "/" + ownParseBad + ")");
			}
			else
			{
				stringBuilder.AppendLine("ok   своя-опции: ts_up/ttl/md5/ack_drop/badsum, mid-4 с шаблоном, учёт TTL-подделки, MD5 при выключенной настройке, память отказов, разбор ttl/fool");
			}
			Buffer.BlockCopy(ownOrig, 0, array2, 0, array2.Length);
			_testSink = new List<TestSeg>();
			bool flag21 = SendFakeDSplit(array2, (uint)array2.Length, addr, num7, num8);
			List<TestSeg> testSink9 = _testSink;
			_testSink = null;
			uint val;
			bool flag22 = TryGetTsVal(array2, num7, num8, out val);
			byte[] array7 = ((_googlePattern != null && _googlePattern.Length > 0) ? _googlePattern : _multiPattern);
			bool flag23 = true;
			foreach (TestSeg item10 in testSink9)
			{
				if (item10.BuiltLen != num7 + num8 + item10.Payload.Length || item10.Ttl != array2[8] || !item10.IpSumOk)
				{
					flag23 = false;
				}
			}
			bool flag24 = testSink9.Count == 6 && testSink9[0].Seq == 1 && testSink9[1].Seq == 1 && testSink9[2].Seq == 1 && testSink9[3].Seq == 2 && testSink9[4].Seq == 2 && testSink9[5].Seq == 2;
			bool flag25 = array7 != null && array7.Length > 0 && testSink9[0].Payload.Length == 1 && testSink9[0].Payload[0] == array7[0] && SameSpan(testSink9[2].Payload, 0, testSink9[0].Payload, 0, testSink9[0].Payload.Length) && SameSpan(testSink9[3].Payload, 0, testSink9[5].Payload, 0, testSink9[3].Payload.Length);
			bool flag26 = testSink9[0].TsBroken && testSink9[2].TsBroken && testSink9[3].TsBroken && testSink9[5].TsBroken && (!flag22 || (testSink9[0].TsVal == (uint)((int)val + -600000) && testSink9[3].TsVal == (uint)((int)val + -600000))) && testSink9[0].TsVal == testSink9[2].TsVal && testSink9[3].TsVal == testSink9[5].TsVal;
			if (!flag21)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: не собрался");
			}
			else if (testSink9.Count != 6)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: сегментов " + testSink9.Count + " (ожидалось 6)");
			}
			else if (!flag24)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: seq " + testSink9[0].Seq + "/" + testSink9[3].Seq + " (ожидалось S,S,S,S+1,S+1,S+1)");
			}
			else if (testSink9[1].Payload.Length != 1 || testSink9[4].Payload.Length != array.Length - 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: длины настоящих частей " + testSink9[1].Payload.Length + "/" + testSink9[4].Payload.Length);
			}
			else if (!SameSpan(testSink9[1].Payload, 0, array2, num7 + num8, 1))
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: первая часть не первый байт ClientHello");
			}
			else if (!SameSpan(testSink9[4].Payload, 0, array2, num7 + num8 + 1, array.Length - 1))
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: вторая часть не совпала с ClientHello[1..]");
			}
			else if (!flag23)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: длина/TTL/IP-сумма одного из сегментов");
			}
			else if (!flag25)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: байты подделок не по шаблону (fake1 = 1 б, fake2 = " + (array.Length - 1) + " б)");
			}
			else if (!flag26)
			{
				num++;
				stringBuilder.AppendLine("FAIL fakeDs: TS подделок " + testSink9[0].TsVal + "/" + testSink9[2].TsVal + "/" + testSink9[3].TsVal + "/" + testSink9[5].TsVal + " (ожидалось сдвиг и равенство внутри пары)");
			}
			else
			{
				stringBuilder.AppendLine("ok   fakeDs: 6 сегментов (fake1, P1, fake1, fake2, P2, fake2), подделки с реально сдвинутым TS");
			}
			byte[] array8 = new byte[array.Length + num7 + num8];
			Buffer.BlockCopy(array2, 0, array8, 0, num7 + num8);
			Buffer.BlockCopy(array, 0, array8, num7 + num8, array.Length);
			array8[num7 + 13] = 2;
			int num41 = num7 + num8;
			SynDataFlows.Clear();
			_testSink = new List<TestSeg>();
			SynDataEnabled = true;
			bool flag27 = MaybeSendSynData(array8, (uint)num41, addr, num7, num8);
			List<TestSeg> testSink10 = _testSink;
			_testSink = null;
			SynDataEnabled = false;
			if (!flag27)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: не отправился");
			}
			else if (testSink10.Count != 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: сегментов " + testSink10.Count);
			}
			else if (testSink10[0].Seq != 1)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: seq " + testSink10[0].Seq + " (должен совпадать с SYN, S)");
			}
			else if (testSink10[0].Payload.Length != 16)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: данных " + testSink10[0].Payload.Length + " байт");
			}
			else if (testSink10[0].TsBroken || !testSink10[0].IpSumOk)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: испорчен TS или сумма");
			}
			else
			{
				bool flag28 = true;
				for (int num42 = 0; num42 < 16; num42++)
				{
					if (testSink10[0].Payload[num42] != 0)
					{
						flag28 = false;
						break;
					}
				}
				if (!flag28)
				{
					num++;
					stringBuilder.AppendLine("FAIL syndata: не нули");
				}
				else
				{
					stringBuilder.AppendLine("ok   syndata: копия SYN с 16 нулями на том же seq S, оригинал не меняется");
				}
			}
			byte[] array9 = (byte[])array8.Clone();
			SynDataFlows.Clear();
			SynDataEnabled = true;
			byte[] array10 = new byte[num41];
			Buffer.BlockCopy(array8, 0, array10, 0, num41);
			int dstOffset = num7 + 20;
			byte[] array11 = new byte[4] { 34, 4, 0, 0 };
			Buffer.BlockCopy(array11, 0, array10, dstOffset, array11.Length);
			array10[num7 + 12] = (byte)(20 + array11.Length >> 2 << 4);
			array10[num7 + 13] = 2;
			_testSink = new List<TestSeg>();
			bool flag29 = MaybeSendSynData(array10, (uint)num41, addr, num7, num8);
			int count3 = _testSink.Count;
			_testSink = null;
			byte[] array12 = new byte[num41];
			Buffer.BlockCopy(array8, 0, array12, 0, num41);
			byte[] array13 = new byte[6] { 254, 6, 249, 137, 0, 0 };
			Buffer.BlockCopy(array13, 0, array12, dstOffset, array13.Length);
			array12[num7 + 12] = (byte)(20 + array13.Length >> 2 << 4);
			array12[num7 + 13] = 2;
			_testSink = new List<TestSeg>();
			bool flag30 = MaybeSendSynData(array12, (uint)num41, addr, num7, num8);
			int count4 = _testSink.Count;
			_testSink = null;
			byte[] array14 = new byte[num41];
			Buffer.BlockCopy(array8, 0, array14, 0, num41);
			byte[] array15 = new byte[4] { 34, 1, 0, 0 };
			Buffer.BlockCopy(array15, 0, array14, dstOffset, array15.Length);
			array14[num7 + 12] = (byte)(20 + array15.Length >> 2 << 4);
			array14[num7 + 13] = 2;
			_testSink = new List<TestSeg>();
			bool flag31 = MaybeSendSynData(array14, (uint)num41, addr, num7, num8);
			int count5 = _testSink.Count;
			_testSink = null;
			SynDataFlows.Clear();
			_testSink = new List<TestSeg>();
			bool flag32 = MaybeSendSynData(array8, (uint)num41, addr, num7, num8);
			bool flag33 = MaybeSendSynData(array8, (uint)num41, addr, num7, num8);
			bool flag34 = MaybeSendSynData(array8, (uint)num41, addr, num7, num8);
			_testSink = null;
			SynDataEnabled = false;
			bool flag35 = true;
			for (int num43 = 0; num43 < array8.Length; num43++)
			{
				if (array8[num43] != array9[num43])
				{
					flag35 = false;
				}
			}
			bool flag36 = count3 != 0 || flag29;
			bool flag37 = count4 != 0 || flag30;
			bool flag38 = count5 != 0 || flag31;
			if (flag36 || flag37 || flag38)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: TFO/Exp/битая опция не пропущены (отправлено " + count3 + "/" + count4 + "/" + count5 + ", флаги " + flag29 + "/" + flag30 + "/" + flag31 + ")");
			}
			else if (!flag35)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: оригинальный SYN изменился");
			}
			else if (!flag32 || !flag33 || flag34)
			{
				num++;
				stringBuilder.AppendLine("FAIL syndata: повторы " + flag32 + "/" + flag33 + "/" + flag34);
			}
			else
			{
				stringBuilder.AppendLine("ok   syndata: TFO (34), Experimental (254), битая опция и повторы пропускаются, оригинал не меняется");
			}
			byte[] array16 = new byte[40];
			array16[0] = 0;
			array16[1] = 1;
			array16[4] = 33;
			array16[5] = 18;
			array16[6] = 164;
			array16[7] = 66;
			byte[] array17 = new byte[60];
			array17[0] = 128;
			array17[1] = 120;
			byte[] array18 = new byte[40];
			array18[0] = 129;
			array18[1] = 201;
			byte[] array19 = new byte[40];
			array19[0] = 66;
			array19[1] = 2;
			int num44 = ClassifyVoice(array16, 0, array16.Length);
			int num45 = ClassifyVoice(array17, 0, array17.Length);
			int num46 = ClassifyVoice(array18, 0, array18.Length);
			int num47 = ClassifyVoice(array19, 0, array19.Length);
			int num48 = ClassifyVoice(array16, 0, 8);
			byte[] array20 = new byte[74];
			array20[0] = 0;
			array20[1] = 1;
			array20[2] = 0;
			array20[3] = 70;
			array20[4] = 0;
			array20[5] = 5;
			array20[6] = 170;
			array20[7] = 159;
			byte[] array21 = new byte[60];
			array21[0] = 128;
			array21[1] = 200;
			byte[] array22 = new byte[52];
			array22[0] = 129;
			array22[1] = 201;
			int num49 = ClassifyVoice(array20, 0, array20.Length);
			int num50 = ClassifyVoice(array21, 0, array21.Length);
			int num51 = ClassifyVoice(array22, 0, array22.Length);
			byte[] array23 = new byte[90];
			array23[0] = 0;
			array23[1] = 2;
			array23[2] = 0;
			array23[3] = 70;
			array23[4] = 0;
			array23[5] = 128;
			int num52 = ClassifyVoice(array23, 0, array23.Length);
			byte[] array24 = new byte[40];
			array24[0] = 0;
			array24[1] = 16;
			int num53 = ClassifyVoice(array24, 0, array24.Length);
			byte[] array25 = new byte[74];
			array25[0] = 0;
			array25[1] = 1;
			array25[2] = 0;
			array25[3] = 70;
			int num54 = ClassifyVoice(array25, 0, array25.Length);
			byte[] array26 = new byte[74];
			array26[0] = 0;
			array26[1] = 1;
			array26[2] = 0;
			array26[3] = 70;
			array26[20] = 1;
			int num55 = ClassifyVoice(array26, 0, array26.Length);
			byte[] arrayPort = new byte[74];
			arrayPort[1] = 1;
			arrayPort[3] = 70;
			arrayPort[72] = 95;
			arrayPort[73] = 100;
			int numPort = ClassifyVoice(arrayPort, 0, arrayPort.Length);
			byte[] array27 = new byte[20]
			{
				0, 1, 0, 12, 0, 0, 0, 0, 0, 0,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0
			};
			int num56 = ClassifyVoice(array27, 0, array27.Length);
			if (num44 != 1 || num45 != 2 || num46 != 2 || num47 != 0 || num48 != 0 || num49 != 4 || num50 != 2 || num51 != 2 || num52 != 3 || num53 != 3 || num54 != 4 || num55 != 0 || numPort != 4 || num56 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос: STUN=" + num44 + ", RTP=" + num45 + ", RTCP=" + num46 + ", чужой=" + num47 + ", короткий=" + num48 + "; боевые Discord: IP Discovery=" + num49 + ", RTP=" + num50 + ", RTCP=" + num51 + "; ответ STUN=" + num52 + ", ошибка STUN=" + num53 + "; IP Discovery=" + num54 + ", грязный Discovery=" + num55 + ", STUN с неверной длиной=" + num56 + ", Discovery с портом=" + numPort);
			}
			else
			{
				stringBuilder.AppendLine("ok   голос: STUN-запрос/RTP/RTCP распознаются (в т.ч. боевые образцы Discord с cookie 0005 и PT=72), STUN-ответ помечен как «не наш» (fake не ставим), Discord Voice IP Discovery отличён от STUN, чужой UDP не трогаем");
			}
			byte[] array28 = new byte[28 + array17.Length];
			array28[0] = 69;
			array28[8] = 64;
			array28[9] = 17;
			array28[12] = 192;
			array28[13] = 168;
			array28[14] = 0;
			array28[15] = 2;
			array28[16] = 162;
			array28[17] = 159;
			array28[18] = 138;
			array28[19] = 232;
			array28[20] = 31;
			array28[21] = 144;
			array28[22] = 75;
			array28[23] = 95;
			Buffer.BlockCopy(array17, 0, array28, 28, array17.Length);
			byte[] array29 = StunFakePayload();
			byte[] array30 = BuildVoiceFake(array28, 20, 1);
			if (array30 == null)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: не собралась");
			}
			else if (array30.Length != 28 + array29.Length)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: длина " + array30.Length);
			}
			else if (array30[8] != array28[8])
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: TTL " + array30[8]);
			}
			else if (array30[4] != 0 || array30[5] != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: IP id не обнулён");
			}
			else if (((array30[24] << 8) | array30[25]) != 8 + array29.Length)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: длина UDP " + ((array30[24] << 8) | array30[25]));
			}
			else if (array30[22] != array28[22] || array30[23] != array28[23])
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: порт получателя не тот");
			}
			else if (!SameSpan(array30, 28, array29, 0, array29.Length))
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: нагрузка не STUN-заготовка");
			}
			else if (array30[28] != 0 || array30[29] != 1 || array30[32] != 33 || array30[33] != 18)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-подделка: STUN-заголовок неверен");
			}
			else
			{
				byte[] array31 = BuildVoiceFake(array28, 20, 4);
				if (array31 == null || array31.Length != 102 || array31[28] != 0 || array31[29] != 1 || array31[31] != 70)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-подделка: IP Discovery 74 б");
				}
				else
				{
					stringBuilder.AppendLine("ok   голос-подделка: STUN " + array30.Length + " б, IP Discovery " + array31.Length + " б, TTL как у оригинала (" + array30[8] + "), IP id 0, заголовки настоящего пакета");
				}
			}
			byte[] array32 = new byte[13]
			{
				22, 254, 253, 0, 0, 0, 0, 0, 0, 0,
				0, 0, 0
			};
			object obj2 = default(object);
			if (ClassifyVoice(array32, 0, array32.Length) != 5)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-L7: DTLS не распознан");
			}
			else
			{
				byte[] array33 = new byte[28 + array17.Length];
				Buffer.BlockCopy(array28, 0, array33, 0, array33.Length);
				byte[] array34 = new byte[array33.Length];
				Buffer.BlockCopy(array33, 0, array34, 0, array33.Length);
				array34[22] = 75;
				array34[23] = 96;
				byte[] array35 = new byte[array33.Length];
				Buffer.BlockCopy(array33, 0, array35, 0, array33.Length);
				array35[12] = 10;
				array35[13] = 0;
				array35[14] = 0;
				array35[15] = 7;
				bool lockTaken = false;
				try
				{
					Monitor.Enter(obj2 = VoiceFlowLock, ref lockTaken);
					VoiceFlowCount.Clear();
				}
				finally
				{
					if (lockTaken)
					{
						Monitor.Exit(obj2);
					}
				}
				int num57 = 0;
				for (int num58 = 0; num58 < 10; num58++)
				{
					if (VoiceFlowAllows(array33, 20, 1, 0) > 0)
					{
						num57++;
					}
				}
				bool flag39 = VoiceFlowAllows(array34, 20, 1, 1) > 0;
				bool flag40 = VoiceFlowAllows(array35, 20, 1, 1) > 0;
				byte[] array36 = BuildVoiceFake(array33, 20, 5);
				byte[] array37 = DtlsFakePayload();
				bool flag41 = array36 != null && array36.Length == 28 + array37.Length && array36[8] == array33[8] && array37.Length == 69 && array37[0] == 22 && array37[1] == 254 && array37[2] == 253 && array37[11] == 0 && array37[12] == 56 && array37[13] == 1 && array37[14] == 0 && array37[15] == 0 && array37[16] == 44 && array37[25] == 254 && array37[26] == 253 && array37[59] == 0 && array37[60] == 0 && array37[61] == 0 && array37[62] == 2 && array37[63] == 19 && array37[64] == 1 && array37[65] == 1 && array37[66] == 0 && array37[67] == 0 && array37[68] == 0;
				if (num57 != 4)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-L7: подделок на поток " + num57 + ", ждали " + 4);
				}
				else if (!flag39)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-L7: соседний поток попал под чужой лимит");
				}
				else if (!flag40)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-L7: поток с другого source IP попал под чужой лимит");
				}
				else if (!flag41)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-L7: DTLS-fake неверен (длина/заголовок record/handshake)");
				}
				else
				{
					stringBuilder.AppendLine("ok   голос-L7: fake на любой вид (STUN/RTP/Discovery/DTLS), " + 4 + " подделки на поток, соседние поток и source IP отдельно, DTLS-fake " + array36.Length + " б, record/handshake 56/44, TTL как у оригинала");
				}
				bool lockTaken2 = false;
				try
				{
					Monitor.Enter(obj2 = VoiceFlowLock, ref lockTaken2);
					VoiceFlowCount.Clear();
				}
				finally
				{
					if (lockTaken2)
					{
						Monitor.Exit(obj2);
					}
				}
			}
			if (TrickName(0) != "hostfakesplit" || TrickName(1) != "fake" || TrickName(2) != "без приёма" || TrickName(3) != "fake+multisplit+seqovl" || TrickName(4) != "multisplit+seqovl" || TrickName(5) != "fake+multidisorder" || TrickName(6) != "fake+fakedsplit")
			{
				num++;
				stringBuilder.AppendLine("FAIL имена приёмов: " + TrickName(0) + "/" + TrickName(1) + "/" + TrickName(2) + "/" + TrickName(3) + "/" + TrickName(4) + "/" + TrickName(5) + "/" + TrickName(6));
			}
			else
			{
				stringBuilder.AppendLine("ok   имена приёмов: hostfakesplit/fake/без приёма/fake+multisplit+seqovl/multisplit+seqovl/fake+multidisorder/fake+fakedsplit");
			}
			byte[] array38 = new byte[num7 + num8];
			Buffer.BlockCopy(array2, 0, array38, 0, array38.Length);
			uint num59 = ReadU32(array38, num9 + 24);
			uint num60 = ReadU32(array38, num9 + 28);
			bool flag42 = BreakTcpTimestamp(array38, num7, num8);
			uint num61 = ReadU32(array38, num9 + 24);
			uint num62 = ReadU32(array38, num9 + 28);
			uint num63 = num59 + 4294367296u;
			if (!flag42)
			{
				num++;
				stringBuilder.AppendLine("FAIL ts: опция timestamp не найдена");
			}
			else if (num61 != num63)
			{
				num++;
				stringBuilder.AppendLine("FAIL ts: TSval " + num61 + " вместо " + num63);
			}
			else if (num62 != num60)
			{
				num++;
				stringBuilder.AppendLine("FAIL ts: TSecr изменился (" + num60 + " → " + num62 + ")");
			}
			else
			{
				stringBuilder.AppendLine("ok   ts: TSval " + num59 + " → " + num61 + " (сдвиг " + -600000 + "), TSecr не тронут");
			}
			byte[] array39 = new byte[4] { 1, 2, 3, 4 };
			byte[] array40 = new byte[num7 + num8 + 200];
			Buffer.BlockCopy(array2, 0, array40, 0, num7 + num8);
			for (int num64 = 0; num64 < 200; num64++)
			{
				array40[num7 + num8 + num64] = (byte)(num64 + 1);
			}
			byte[] dst;
			int newTcpHdr;
			bool flag43 = AddMd5SigOption(array40, num7, num8, out dst, out newTcpHdr);
			int at = -1;
			bool flag44 = flag43 && HasMd5SigOption(dst, num7, newTcpHdr, out at);
			int num65 = num7 + num8;
			bool flag45 = flag43 && dst != null && newTcpHdr == num8 + 20 && dst.Length == array40.Length + 20 && (dst[num7 + 12] >> 4) * 4 == newTcpHdr && at >= num7 + 20 && at <= num65 && dst[at] == 19 && dst[at + 1] == 18 && SameSpan(dst, at + 2, Md5SigMagic, 0, 16) && dst[at + 18] == 1 && dst[at + 19] == 1 && SameSpan(dst, 0, array40, 0, num7 + 12) && SameSpan(dst, num7 + 13, array40, num7 + 13, at - num7 - 13) && (num65 == at || SameSpan(dst, at + 20, array40, at, num65 - at)) && SameSpan(dst, num65 + 20, array40, num65, 200);
			byte[] array41 = new byte[num7 + 36 + 100];
			Buffer.BlockCopy(array2, 0, array41, 0, num7 + 20);
			int num66 = num7 + 20;
			array41[num66] = 8;
			array41[num66 + 1] = 10;
			for (int num67 = 2; num67 < 10; num67++)
			{
				array41[num66 + num67] = (byte)(num67 * 7);
			}
			array41[num66 + 10] = 1;
			array41[num66 + 11] = 1;
			array41[num66 + 12] = 0;
			array41[num66 + 13] = 0;
			array41[num66 + 14] = 0;
			array41[num66 + 15] = 0;
			array41[num7 + 12] = 144;
			uint num68 = 287454020u;
			array41[num7 + 4] = (byte)(num68 >> 24);
			array41[num7 + 5] = (byte)(num68 >> 16);
			array41[num7 + 6] = (byte)(num68 >> 8);
			array41[num7 + 7] = (byte)num68;
			array41[2] = (byte)(num7 + 36 + 100 >> 8);
			array41[3] = (byte)((num7 + 36 + 100) & 0xFF);
			for (int num69 = 0; num69 < 100; num69++)
			{
				array41[num7 + 36 + num69] = (byte)(num69 * 3 + 1);
			}
			byte[] dst2;
			int newTcpHdr2;
			bool flag46 = AddMd5SigOption(array41, num7, 36, out dst2, out newTcpHdr2);
			int at2 = -1;
			bool flag47 = flag46 && HasMd5SigOption(dst2, num7, newTcpHdr2, out at2);
			bool flag48 = flag47 && newTcpHdr2 == 56 && SameSpan(dst2, num66, array41, num66, 10) && SameSpan(dst2, num66 + 10, array41, num66 + 10, 2) && SameSpan(dst2, at2 + 20, array41, num66 + 12, 4) && dst2[num66 + 10] == 1 && dst2[num66 + 11] == 1;
			byte[] array42 = new byte[num7 + 24 + 8];
			Buffer.BlockCopy(array2, 0, array42, 0, num7 + 20);
			array42[num7 + 20] = 5;
			array42[num7 + 21] = 0;
			array42[num7 + 12] = 96;
			byte[] dst3;
			int newTcpHdr3;
			bool flag49 = !AddMd5SigOption(array42, num7, 24, out dst3, out newTcpHdr3);
			Md5SigFoolingSetting = true;
			_testSink = new List<TestSeg>();
			bool flag50 = EmitRaw(array2, num7, num7 + num8, array39, 1u, addr, true);
			TestSeg testSeg5 = ((_testSink.Count == 1) ? _testSink[0] : null);
			_testSink = new List<TestSeg>();
			bool flag51 = EmitRaw(array2, num7, num7 + num8, array39, 1u, addr, false);
			TestSeg testSeg6 = ((_testSink.Count == 1) ? _testSink[0] : null);
			_testSink = null;
			Md5SigFoolingSetting = false;
			_testSink = new List<TestSeg>();
			EmitRaw(array2, num7, num7 + num8, array39, 1u, addr, true);
			TestSeg testSeg7 = ((_testSink.Count == 1) ? _testSink[0] : null);
			_testSink = null;
			int at3 = -1;
			bool flag52 = testSeg5 != null && testSeg5.Raw != null && testSeg5.Md5 && HasMd5SigOption(testSeg5.Raw, num7, testSeg5.TcpHeaderLen, out at3) && testSeg5.IpTotalLen == testSeg5.BuiltLen && testSeg5.BuiltLen == num7 + testSeg5.TcpHeaderLen + array39.Length && testSeg5.TcpHeaderLen == num8 + 20 && SameSpan(testSeg5.Raw, num7 + testSeg5.TcpHeaderLen, array39, 0, array39.Length) && SameSpan(testSeg5.Raw, 12, array2, 12, 8) && SameSpan(testSeg5.Raw, num7 + 20, array2, num7 + 20, 4);
			bool flag53 = flag51 && testSeg6 != null && !testSeg6.Md5 && testSeg6.TcpHeaderLen == num8 && testSeg6.BuiltLen == num7 + num8 + array39.Length && testSeg6.IpTotalLen == testSeg6.BuiltLen;
			if (!flag43)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: опция не добавилась");
			}
			else if (!flag46)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: заголовок с EOL отвергнут");
			}
			else if (!flag49)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: битая цепочка опций принята");
			}
			else if (!flag44 || !flag47)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: парсер не находит MD5 до EOL");
			}
			else if (!flag45)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: геометрия (data offset " + newTcpHdr + ", длина " + dst.Length + ")");
			}
			else if (!flag48)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: порядок в заголовке с EOL (offset " + at2 + ")");
			}
			else if (!flag50 || !flag52)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: подделка EmitRaw без MD5/неверные длина, offset или payload");
			}
			else if (!flag53)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: настоящий сегмент получил MD5 или изменил заголовок");
			}
			else if (testSeg7 == null || testSeg7.Md5 || testSeg7.TcpHeaderLen != num8)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig: с выключенным тумблером подделка изменилась");
			}
			else
			{
				stringBuilder.AppendLine("ok   md5sig: MD5 до EOL, +20 б и +5 слов offset, IP-длина = факт, payload и прежние опции не изменены; реальный сегмент без опции, битая цепочка отвергнута");
			}
			bool md5SigFoolingSetting = Md5SigFoolingSetting;
			Md5SigFoolingSetting = true;
			int insertAt;
			bool flag54 = Md5InsertAt(array2, num7, num8, out insertAt);
			bool flag55 = insertAt >= num7 + 20 && insertAt <= num7 + num8;
			byte[] array43 = (byte[])array2.Clone();
			int num70 = num7 + 20;
			int num71 = num7 + num8;
			int num72 = num70;
			int num73 = array43[num70 + 1];
			if (array43[num70] != 0 && array43[num70] != 1 && num73 >= 2 && num70 + num73 <= num71)
			{
				num72 = num70 + num73;
			}
			if (num72 + 1 < num71)
			{
				array43[num72] = 5;
				array43[num72 + 1] = 0;
			}
			int insertAt2;
			bool flag56 = !Md5InsertAt(array43, num7, num8, out insertAt2);
			byte[] array44 = new byte[num7 + 44 + 16];
			Buffer.BlockCopy(array2, 0, array44, 0, num7 + 20);
			array44[num7 + 12] = (byte)(0xB0 | (array44[num7 + 12] & 0xF));
			int insertAt3;
			bool flag57 = !Md5InsertAt(array44, num7, 44, out insertAt3);
			_testSink = new List<TestSeg>();
			bool flag58 = !SendHostFakeSplit(array43, (uint)array43.Length, addr, num7, num8);
			int count6 = _testSink.Count;
			Flow flow2 = new Flow();
			flow2.BaseSeq = SeqOf(array2, num7);
			flow2.Buf = new byte[200];
			int num74 = array2.Length - (num7 + num8);
			if (num74 > 200)
			{
				num74 = 200;
			}
			if (num74 < 1)
			{
				num74 = 1;
			}
			Buffer.BlockCopy(array2, num7 + num8, flow2.Buf, 0, num74);
			flow2.Len = 200;
			bool flag59 = !SendHostFakeSplitFromBuffer(flow2, 5, 40, array43, addr, num7, num7 + num8);
			int num75 = _testSink.Count - count6;
			_testSink = null;
			byte[] array45 = new byte[num7 + 40 + 120];
			int num76 = array2.Length - (num7 + num8);
			if (num76 > 120)
			{
				num76 = 120;
			}
			if (num76 < 1)
			{
				num76 = 1;
			}
			Buffer.BlockCopy(array2, 0, array45, 0, num7 + 20);
			Buffer.BlockCopy(array2, num7 + num8, array45, num7 + 40, num76);
			array45[num7 + 12] = (byte)(0xA0 | (array45[num7 + 12] & 0xF));
			array45[num7 + 20] = 1;
			array45[num7 + 21] = 1;
			array45[num7 + 22] = 8;
			array45[num7 + 23] = 10;
			array45[num7 + 32] = 5;
			array45[num7 + 33] = 0;
			for (int num77 = 34; num77 < 40; num77++)
			{
				array45[num7 + num77] = 0;
			}
			int insertAt4;
			bool flag60 = !Md5InsertAt(array45, num7, 40, out insertAt4);
			byte[] array46 = new byte[num7 + 44 + 200];
			Buffer.BlockCopy(array2, 0, array46, 0, num7 + 20);
			array46[num7 + 12] = (byte)(0xB0 | (array46[num7 + 12] & 0xF));
			array46[num7 + 20] = 1;
			array46[num7 + 21] = 1;
			array46[num7 + 22] = 8;
			array46[num7 + 23] = 10;
			for (int num78 = 24; num78 < 44; num78++)
			{
				array46[num7 + num78] = 0;
			}
			Flow flow3 = new Flow();
			flow3.BaseSeq = SeqOf(array2, num7);
			flow3.Buf = new byte[200];
			flow3.Len = 200;
			flow3.Mss = 1400;
			byte[] pat = new byte[8] { 1, 2, 3, 4, 5, 6, 7, 8 };
			_testSink = new List<TestSeg>();
			bool flag61 = SendSplitPatternFromBuffer(flow3, array46, addr, num7, num7 + 44, pat, 0, 0, 1);
			int count7 = _testSink.Count;
			_testSink = new List<TestSeg>();
			bool flag62 = !SendSplitPatternFromBuffer(flow3, array46, addr, num7, num7 + 44, pat, 1, 0, 1);
			int count8 = _testSink.Count;
			_testSink = null;
			bool flag63 = flag60 && flag61 && count7 > 0 && flag62 && count8 == 0;
			byte[] array47 = new byte[65470];
			for (int num79 = 0; num79 < array47.Length; num79++)
			{
				array47[num79] = (byte)(num79 * 5 + 1);
			}
			_testSink = new List<TestSeg>();
			bool flag64 = EmitRaw(array2, num7, num7 + num8, array47, 7u, addr, true);
			TestSeg testSeg8 = ((_testSink.Count == 1) ? _testSink[0] : null);
			_testSink = null;
			bool flag65 = flag64 && testSeg8 != null && !testSeg8.Md5 && testSeg8.IpTotalLen == testSeg8.BuiltLen && testSeg8.BuiltLen == num7 + num8 + array47.Length;
			Md5SigFoolingSetting = md5SigFoolingSetting;
			if (!flag54 || !flag55)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig/preflight: Md5InsertAt не нашёл место в исправном заголовке");
			}
			else if (!flag56)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig/preflight: битая цепочка опций принята");
			}
			else if (!flag57)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig/preflight: tcpHdr=44 признан годным под MD5");
			}
			else if (!flag58 || count6 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig/preflight: hostfakesplit отправил префикс при битой цепочке (" + count6 + ")");
			}
			else if (!flag59 || num75 != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig/preflight: буферный hostfakesplit отправил префикс при битой цепочке (" + num75 + ")");
			}
			else if (!flag63)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig/preflight: ALT6 с fakes=0 без MD5 отклонён или ALT6 с fake прошёл без MD5-преflight (brokenAfterTs=" + flag60 + " alt6Ok=" + flag61 + " sent=" + count7 + " fakesRejected=" + flag62 + " fakeSent=" + count8 + ")");
			}
			else if (!flag65)
			{
				num++;
				stringBuilder.AppendLine("FAIL md5sig/preflight: переполнение total length не обработано (md5=" + (testSeg8 != null && testSeg8.Md5) + ")");
			}
			else
			{
				stringBuilder.AppendLine("ok   md5sig/preflight: битая цепочка и tcpHdr=44 отсечены до отправки, переполнение 65535 → подделка без MD5");
			}
			string text4 = ReverseFlowKeyOf("192.168.0.163:35726:142.250.181.195:443");
			if (text4 != "142.250.181.195:443:192.168.0.163:35726")
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи: ReverseFlowKeyOf(192.168.0.163:35726:142.250.181.195:443) = " + text4 + " вместо 142.250.181.195:443:192.168.0.163:35726");
			}
			else if (ReverseFlowKeyOf("10.8.0.1:41544:192.0.2.1:8443") != "192.0.2.1:8443:10.8.0.1:41544")
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи: второй обратный ключ собрался неверно");
			}
			else if (ReverseFlowKeyOf("мусор") != null || ReverseFlowKeyOf("1:2:3") != null)
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи: кривой ключ не отвергнут");
			}
			else
			{
				stringBuilder.AppendLine("ok   ключи: 192.168.0.163:35726:142.250.181.195:443 → " + text4 + " (RST/ответы узнают поток по 4-tuple)");
			}
			// HandledHosts: живой поток с ответами не исчезает из снимка через 120 с, мёртвые обратные ключи убираются
			string hhLiveKey = "192.168.0.163:35726:142.250.181.195:443";
			string hhLiveRev = "142.250.181.195:443:192.168.0.163:35726";
			string hhDeadKey = "192.168.0.163:35727:142.250.181.195:443";
			string hhDeadRev = "142.250.181.195:443:192.168.0.163:35727";
			DateTime hhNow = DateTime.UtcNow;
			bool hhOk = false;
			string hhSnap = "";
			try
			{
				lock (Sync)
				{
					HandledHosts.Clear();
					HandledAt.Clear();
					RespLast.Clear();
					RespBytes.Clear();
					RespWant.Clear();
					RespHead.Clear();
					HandledHosts[hhLiveKey] = "youtubei.googleapis.com";
					HandledAt[hhLiveKey] = hhNow.AddSeconds(-300.0);
					HandledHosts[hhLiveRev] = "youtubei.googleapis.com";
					RespBytes[hhLiveKey] = 4096L;
					RespLast[hhLiveKey] = hhNow.AddSeconds(-5.0);
					HandledHosts[hhDeadKey] = "old.example.com";
					HandledAt[hhDeadKey] = hhNow.AddSeconds(-300.0);
					HandledHosts[hhDeadRev] = "old.example.com";
				}
				SweepFlowsCore(hhNow);
				hhSnap = HostTrafficSnapshot();
				lock (Sync)
				{
					hhOk = !HandledAt.ContainsKey(hhLiveKey) && HandledHosts.ContainsKey(hhLiveKey) && HandledHosts.ContainsKey(hhLiveRev)
						&& !HandledHosts.ContainsKey(hhDeadKey) && !HandledHosts.ContainsKey(hhDeadRev)
						&& hhSnap.IndexOf("youtubei.googleapis.com\t142.250.181.195\t4096\t", StringComparison.Ordinal) >= 0
						&& hhSnap.IndexOf("old.example.com", StringComparison.Ordinal) < 0;
					HandledHosts.Clear();
					HandledAt.Clear();
					RespLast.Clear();
					RespBytes.Clear();
					RespWant.Clear();
					RespHead.Clear();
				}
			}
			catch
			{
				hhOk = false;
			}
			if (!hhOk)
			{
				num++;
				stringBuilder.AppendLine("FAIL потоки: HandledHosts чистит живые потоки или копит обратные ключи (снимок: " + hhSnap.Replace("\n", " | ").Replace("\t", " ") + ")");
			}
			else
			{
				stringBuilder.AppendLine("ok   потоки: HandledHosts держит поток с живыми ответами и убирает мёртвые обратные ключи");
			}
			byte[] array48 = new byte[52];
			array48[0] = 70;
			array48[2] = (byte)(array48.Length >> 8);
			array48[3] = (byte)(array48.Length & 0xFF);
			array48[8] = 60;
			array48[9] = 6;
			array48[12] = 142;
			array48[13] = 250;
			array48[14] = 181;
			array48[15] = 195;
			array48[16] = 192;
			array48[17] = 168;
			array48[18] = 0;
			array48[19] = 163;
			array48[20] = 1;
			array48[21] = 1;
			array48[22] = 1;
			array48[23] = 0;
			int num80 = 24;
			array48[num80] = 1;
			array48[num80 + 1] = 187;
			array48[num80 + 2] = 139;
			array48[num80 + 3] = 142;
			array48[num80 + 12] = 80;
			string text5 = ReverseFlowKey(array48, array48.Length);
			if (text5 != "192.168.0.163:35726:142.250.181.195:443")
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи/пакет: ReverseFlowKey(IHL 24) = " + text5 + " вместо 192.168.0.163:35726:142.250.181.195:443");
			}
			else if (ReverseFlowKey(array48, 40) != null)
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи/пакет: обрезанный пакет не отвергнут");
			}
			else if (ReverseFlowKey(array48, 42) != null)
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи/пакет: пакет без полного TCP-заголовка не отвергнут");
			}
			else if (ReverseFlowKey(array48, 44) != "192.168.0.163:35726:142.250.181.195:443")
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи/пакет: ровно заголовок (IHL+TCP, 44 байта) отвергнут");
			}
			else if (ReverseFlowKey(array48, 45) != "192.168.0.163:35726:142.250.181.195:443")
			{
				num++;
				stringBuilder.AppendLine("FAIL ключи/пакет: заголовок с минимальным payload (45 байт) отвергнут");
			}
			else
			{
				stringBuilder.AppendLine("ok   ключи/пакет: входящий с IHL 24 → " + text5 + " (смещения по IHL)");
			}
			string text6 = IpSniProbe.Classify(true, true, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0);
			string text7 = IpSniProbe.Classify(true, true, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0);
			string text8 = IpSniProbe.Classify(true, true, 1, 1, 0, 0, 0, 0, 0, 1, 0, 0);
			string text9 = IpSniProbe.Classify(true, true, 1, 1, 0, 0, 0, 0, 1, 0, 0, 0);
			string text10 = IpSniProbe.Classify(true, true, 1, 1, 0, 0, 0, 0, 0, 0, 1, 0);
			string text11 = IpSniProbe.Classify(true, false, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0);
			string text12 = IpSniProbe.Classify(true, true, 2, 2, 0, 0, 0, 1, 0, 0, 0, 1);
			string text13 = IpSniProbe.Classify(true, true, 2, 2, 0, 0, 0, 1, 0, 0, 1, 0);
			string text14 = IpSniProbe.Classify(true, true, 2, 2, 0, 0, 0, 1, 0, 1, 0, 0);
			string text15 = IpSniProbe.Classify(true, true, 2, 2, 0, 0, 0, 1, 1, 0, 0, 0);
			string text16 = IpSniProbe.Classify(true, true, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0);
			string text17 = IpSniProbe.Classify(true, true, 1, 1, 0, 0, 0, 1, 0, 0, 0, 0);
			string text18 = IpSniProbe.Classify(true, true, 1, 1, 0, 0, 0, 0, 0, 0, 0, 1);
			string text19 = IpSniProbe.Classify(true, true, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
			string text20 = IpSniProbe.Classify(false, false, 1, 0, 1, 0, 0, 0, 0, 0, 0, 0);
			if (text6.IndexOf("по IP", StringComparison.OrdinalIgnoreCase) < 0 || text7.IndexOf("по IP", StringComparison.OrdinalIgnoreCase) < 0 || text8.IndexOf("TLS рвётся после успешного TCP", StringComparison.OrdinalIgnoreCase) < 0 || text8.IndexOf("похоже на блокировку по SNI", StringComparison.OrdinalIgnoreCase) >= 0 || text9.IndexOf("TLS виснет после успешного TCP", StringComparison.OrdinalIgnoreCase) < 0 || text10.IndexOf("не похожей на дроп или сброс", StringComparison.OrdinalIgnoreCase) < 0 || text11.IndexOf("вердикт невозможен", StringComparison.OrdinalIgnoreCase) < 0 || text12.IndexOf("противоречивы", StringComparison.OrdinalIgnoreCase) < 0 || text13.IndexOf("противоречивы", StringComparison.OrdinalIgnoreCase) < 0 || text14.IndexOf("противоречивы", StringComparison.OrdinalIgnoreCase) < 0 || text15.IndexOf("противоречивы", StringComparison.OrdinalIgnoreCase) < 0 || text16.IndexOf("не похожей на дроп или сброс", StringComparison.OrdinalIgnoreCase) < 0 || text17.IndexOf("ограничений не видно", StringComparison.OrdinalIgnoreCase) < 0 || text18.IndexOf("ошибка проверки сертификата", StringComparison.OrdinalIgnoreCase) < 0 || text19.IndexOf("DNS не отдал", StringComparison.OrdinalIgnoreCase) < 0 || text20.IndexOf("вердикт невозможен", StringComparison.OrdinalIgnoreCase) < 0 || IpSniProbe.FailureKind(new TimeoutException("t")) != 1 || IpSniProbe.FailureKind(new SocketException(10060)) != 1 || IpSniProbe.FailureKind(new SocketException(10054)) != 2 || IpSniProbe.FailureKind(new SocketException(10061)) != 3 || IpSniProbe.FailureKind(new InvalidOperationException("x")) != 3)
			{
				num++;
				stringBuilder.AppendLine("FAIL активная проба: типы ошибок или классификация IP/SNI/unknown/контроля различаются неверно");
			}
			else
			{
				stringBuilder.AppendLine("ok   активная проба: таймаут/RST/прочее по типу и вердикты IP/SNI/unknown/контроль различаются офлайн");
			}
			string domain;
			string error;
			bool flag66 = DomainList.TryNormalize("https://WWW.Example.COM/watch?v=1", out domain, out error) && domain == "www.example.com";
			string domain2;
			string error2;
			bool flag67 = DomainList.TryNormalize("*.Example.com.", out domain2, out error2) && domain2 == "example.com";
			string domain3;
			string error3;
			bool flag68 = DomainList.TryNormalize("user@example.com:8443/path", out domain3, out error3) && domain3 == "example.com";
			string domain4;
			string error4;
			bool flag69 = DomainList.TryNormalize("93.184.216.34", out domain4, out error4);
			string domain5;
			string error5;
			bool flag70 = DomainList.TryNormalize("co.uk", out domain5, out error5);
			string domain6;
			string error6;
			bool flag71 = DomainList.TryNormalize("localhost", out domain6, out error6);
			string domain7;
			string error7;
			bool flag72 = DomainList.TryNormalize("two words.com", out domain7, out error7);
			string domain8;
			string error8;
			bool flag73 = DomainList.TryNormalize("com.ru", out domain8, out error8);
			string domain9;
			string error9;
			bool flag74 = DomainList.TryNormalize("github.io", out domain9, out error9);
			string domain10;
			string error10;
			bool flag75 = DomainList.TryNormalize("https://ПРИМЕР.РФ/путь", out domain10, out error10) && domain10 == "xn--e1afmkfd.xn--p1ai";
			string domain11;
			string error11;
			bool flag76 = DomainList.TryNormalize("[2001:db8::1]", out domain11, out error11);
			string domain12;
			string error12;
			bool flag77 = DomainList.TryNormalize("mega.co.nz", out domain12, out error12) && domain12 == "mega.co.nz";
			if (!flag66 || !flag67 || !flag68 || flag69 || flag70 || flag71 || flag72 || flag73 || flag74 || !flag75 || flag76 || !flag77 || !DomainList.HostMatches("cdn.example.com", "example.com") || DomainList.HostMatches("notexample.com", "example.com") || DomainList.CountDomains("# заметка\n\nA.com\nb.com\n") != 2 || DomainList.AppendLine("a.com", "b.com") != "a.com\nb.com\n" || DomainList.FindInLines(new string[3] { "# x", "^mega.co.nz", " other.com" }, "mega.co.nz") == null || DomainList.FindInLines(new string[1] { "example.com # note" }, "example.com") == null || DomainList.EntryHost("*.example.com") != "example.com" || DomainList.EntryHost("^example.com") != "example.com" || DomainList.EntryHost("# x") != null || DomainList.EntryHost("192.0.2.0/24") != "192.0.2.0/24" || DomainList.EntryHost("2001:db8::1") != "2001:db8::1" || DomainList.EntryHost("192.0.2.1") != "192.0.2.1" || DomainList.MergeLines("a.com\n", "b.com\n") != "a.com\nb.com\n" || DomainList.MergeLines("^a.com\n", "a.com\nb.com\n") != "^a.com\nb.com\n" || DomainList.MergeLines("a.com\n", "^a.com\n") != "^a.com\n" || DomainList.MergeLines("b.com\na.com\n", "a.com\n^a.com\n") != "b.com\n^a.com\n" || DomainList.MergeLines("# note\na.com\n", "# note\na.com\n") != "# note\na.com\n" || DomainList.ToTargetEntry("example.com") != "^example.com" || !DomainList.CoversSubdomains("^example.com") || !DomainList.CoversSubdomains("*.example.com") || DomainList.CoversSubdomains("example.com") || DomainList.FindCovering(new string[1] { "example.com" }, "www.example.com") != "example.com" || DomainList.FindCovering(new string[1] { "^example.com" }, "www.example.com") != "example.com" || DomainList.FindCovering(new string[1] { "example.com" }, "notexample.com") != null)
			{
				num++;
				stringBuilder.AppendLine("FAIL домены: нормализация URL/порта/звёздочки, отсев IP и публичных суффиксов, матчинг поддоменов");
			}
			else
			{
				stringBuilder.AppendLine("ok   домены: URL/порт/звёздочка нормализуются, IP и публичные суффиксы отсеиваются, поддомены матчатся, дубли не плодятся, копии списков объединяются без потерь");
			}
			if (!ShouldSuppressRst(true, false, true, true, true, 0) || ShouldSuppressRst(false, false, true, true, true, 0) || ShouldSuppressRst(true, true, true, true, true, 0) || ShouldSuppressRst(true, false, false, true, true, 0) || ShouldSuppressRst(true, false, true, false, true, 0) || ShouldSuppressRst(true, false, true, true, false, 0) || ShouldSuppressRst(true, false, true, true, true, 3))
			{
				num++;
				stringBuilder.AppendLine("FAIL rst: политика подавления");
			}
			else
			{
				stringBuilder.AppendLine("ok   rst: подавляем только RST своего потока к нашей цели в окне после приёма, с лимитом на поток");
			}
			if (!RstFreshForVoice(false, true, false) || RstFreshForVoice(false, false, true) || !RstFreshForVoice(true, false, true) || RstFreshForVoice(true, false, false) || RstSuppressLimitFor(false) != 3 || RstSuppressLimitFor(true) != int.MaxValue || !ShouldSuppressRst(true, false, true, true, true, 500, RstSuppressLimitFor(true)) || ShouldSuppressRst(true, false, true, true, true, 500, RstSuppressLimitFor(false)))
			{
				num++;
				stringBuilder.AppendLine("FAIL rst: голосовому потоку — подавление RST, пока сервер шлёт данные, без лимита 3");
			}
			else
			{
				stringBuilder.AppendLine("ok   rst: голосовой поток (*.discord.media, gateway.discord.gg) держит RST-подавление, пока идут данные сервера, без лимита 3");
			}
			// Голосовой поток без приёма (gateway.discord.gg): SNI запоминается отдельно от HandledHosts,
			// RST подавляется, пока сервер шлёт данные, и проходит в стек, если данных сервера нет.
			string vfKey = "10.0.0.2:55555:162.159.130.234:443";
			lock (Sync)
			{
				HandledHosts.Remove(vfKey);
				HandledAt.Remove(vfKey);
				RespLast.Remove(vfKey);
				RstSuppCount.Remove(vfKey);
				VoiceFlowHosts.Remove(vfKey);
			}
			NoteVoiceFlow(vfKey, "gateway.discord.gg");
			string vfHost = RstFlowHost(vfKey);
			bool vfUnhandled;
			lock (Sync)
			{
				vfUnhandled = !HandledHosts.ContainsKey(vfKey) && !HandledAt.ContainsKey(vfKey);
			}
			bool vfPrevDrop = _rstDropMode;
			_rstDropMode = true;
			bool vfNoData = TrySuppressRst(vfKey, vfHost);
			lock (Sync)
			{
				RespLast[vfKey] = DateTime.UtcNow;
			}
			bool vfFresh = TrySuppressRst(vfKey, vfHost);
			_rstDropMode = vfPrevDrop;
			lock (Sync)
			{
				RespLast.Remove(vfKey);
				RstSuppCount.Remove(vfKey);
				VoiceFlowHosts.Remove(vfKey);
			}
			if (!vfUnhandled || vfHost != "gateway.discord.gg" || vfNoData || !vfFresh)
			{
				num++;
				stringBuilder.AppendLine("FAIL rst: голосовой поток без приёма (gateway) — SNI в RstLoop, RST подавлен только при свежих данных сервера");
			}
			else
			{
				stringBuilder.AppendLine("ok   rst: голосовой поток без приёма (gateway.discord.gg) находится по SNI в RstLoop, RST подавлен при свежих данных сервера и проходит без них");
			}
			string host;
			if (!TryResolveHost("^example.com", out host) || host != "example.com" || !TryResolveHost("*.example.com ", out host) || host != "example.com" || TryResolveHost("192.0.2.0/24", out host) || TryResolveHost("example.com:443", out host) || TryResolveHost("2001:db8::1", out host) || TryResolveHost("", out host))
			{
				num++;
				stringBuilder.AppendLine("FAIL резолв целей: разбор строк целей для DNS");
			}
			else
			{
				stringBuilder.AppendLine("ok   резолв целей: ^/*. снимаются, сети, адреса и порты не резолвятся");
			}
			if (!IsPublicIpv4(134744072u) || IsPublicIpv4(3232235777u) || IsPublicIpv4(167772161u) || IsPublicIpv4(2130706433u) || IsPublicIpv4(3758096385u) || IsPublicIpv4(2851995905u) || IsPublicIpv4(1681915905u) || IsPublicIpv4(3221225985u) || IsPublicIpv4(3227017985u))
			{
				num++;
				stringBuilder.AppendLine("FAIL ipv4: публичность адреса для QUIC-целей");
			}
			else
			{
				stringBuilder.AppendLine("ok   ipv4: приватные, CGNAT, link-local и служебные адреса не попадают в цели");
			}
			if (NextTrickAfterFail(0, false, true, true) != 1 || NextTrickAfterFail(1, false, true, true) != 3 || NextTrickAfterFail(3, false, true, true) != 4 || NextTrickAfterFail(4, false, true, true) != 5 || NextTrickAfterFail(5, false, true, true) != 6 || NextTrickAfterFail(6, false, true, true) != 2 || NextTrickAfterFail(1, true, true, true) != 2 || NextTrickAfterFail(2, true, true, true) != 2 || NextTrickAfterFail(4, false, false, true) != 5)
			{
				num++;
				stringBuilder.AppendLine("FAIL откат приёма: порядок 0→1→3→4→5→6→без обхода");
			}
			else
			{
				stringBuilder.AppendLine("ok   откат приёма: 0→1→3→4→5→6, fake→«без обхода» после второго провала, без шаблона 3/4 пропускаются");
			}

			if (DefaultTrickFor("discord.com") != 0 || DefaultTrickFor("media.discordapp.net") != 0 || DefaultTrickFor("discord.gg") != 0 || DefaultTrickFor("gateway.discord.gg") != 0 || DefaultTrickFor("cdn.discordapp.com") != 0 || DefaultTrickFor("updates.discord.com") != 0 || DefaultTrickFor(null) != 0 || DefaultTrickFor("discordapp.com") != 0 || DefaultTrickFor("discordapp.net") != 0 || DefaultTrickFor("x.discord.media") != 0 || DefaultTrickFor("discord.media") != 0 || DefaultTrickFor("finland14094.discord.media") != 0)
			{
				num++;
				stringBuilder.AppendLine("FAIL приём по умолчанию: Discord и голос/демонстрация (*.discord.media) → hostfakesplit (0)");
			}
			else
			{
				stringBuilder.AppendLine("ok   приём по умолчанию: Discord и *.discord.media → hostfakesplit (0)");
			}
			DateTime dateTime = new DateTime(2026, 11, 27, 10, 0, 0);
			if (IsSecondFakeFail(null, dateTime, 10) || IsSecondFakeFail(dateTime, dateTime.AddMinutes(2.0), 10) || !IsSecondFakeFail(dateTime, dateTime.AddMinutes(10.0), 10) || IsOffExpired(dateTime, dateTime.AddMinutes(29.0), 30) || !IsOffExpired(dateTime, dateTime.AddMinutes(30.0), 30) || IsCountedFailure(0, 1) || IsCountedFailure(4, 3) || !IsCountedFailure(1, 1) || IsCountedFailure(1, 2))
			{
				num++;
				stringBuilder.AppendLine("FAIL окна сбоев: второй fake-провал или срок «без обхода»");
			}
			else
			{
				stringBuilder.AppendLine("ok   окна сбоев: второй fake-провал только через " + 10 + " мин, «без обхода» истекает через " + 30 + " мин");
			}
			bool flag78 = true;
			BeginProbe("probe.example", 1, 49152);
			NoteApplied("PROBE.example", 1, 49152);
			if (!EndProbe())
			{
				flag78 = false;
			}
			BeginProbe("probe.example", 1, 49152);
			NoteApplied("probe.example", 1, 49153);
			if (EndProbe())
			{
				flag78 = false;
			}
			BeginProbe("probe.example", 1, 49152);
			NoteApplied("other.example", 1, 49152);
			if (EndProbe())
			{
				flag78 = false;
			}
			BeginProbe("probe.example", 1, 49152);
			NoteApplied("probe.example", 6, 49152);
			if (EndProbe())
			{
				flag78 = false;
			}
			BeginProbe("probe.example", 1, 49152);
			if (EndProbe())
			{
				flag78 = false;
			}
			BeginProbe("probe.example", 1, 49152);
			bool lockTaken3 = false;
			try
			{
				Monitor.Enter(obj2 = AppliedLock, ref lockTaken3);
				_probeUntil = DateTime.UtcNow.AddSeconds(-1.0);
			}
			finally
			{
				if (lockTaken3)
				{
					Monitor.Exit(obj2);
				}
			}
			NoteApplied("probe.example", 1, 49152);
			if (EndProbe())
			{
				flag78 = false;
			}
			NoteApplied("probe.example", 1, 49152);
			if (EndProbe())
			{
				flag78 = false;
			}
			byte[] array49 = new byte[40];
			array49[0] = 69;
			array49[20] = 18;
			array49[21] = 52;
			if (SrcPort(array49, (array49[0] & 0xF) * 4) != 4660)
			{
				flag78 = false;
			}
			byte[] array50 = new byte[44];
			array50[0] = 70;
			array50[24] = 171;
			array50[25] = 205;
			if (SrcPort(array50, (array50[0] & 0xF) * 4) != 43981)
			{
				flag78 = false;
			}
			if (!flag78)
			{
				num++;
				stringBuilder.AppendLine("FAIL атрибуция пробы: порт/хост/приём/окно");
			}
			else
			{
				stringBuilder.AppendLine("ok   атрибуция пробы: свой поток подтверждает, чужой порт/хост/приём и истёкшее окно отклоняются");
			}
			int num81 = 20;
			int num82 = 20;
			int num83 = 8;
			byte[] array51 = new byte[num81 + num82 + num83];
			array51[0] = 69;
			array51[2] = (byte)(array51.Length >> 8);
			array51[3] = (byte)(array51.Length & 0xFF);
			array51[8] = 64;
			array51[9] = 6;
			array51[12] = 10;
			array51[13] = 0;
			array51[14] = 0;
			array51[15] = 1;
			array51[16] = 10;
			array51[17] = 0;
			array51[18] = 0;
			array51[19] = 2;
			array51[10] = 0;
			array51[11] = 0;
			ushort num84 = Checksum16(array51, 0, num81);
			array51[10] = (byte)(num84 >> 8);
			array51[11] = (byte)(num84 & 0xFF);
			array51[20] = 18;
			array51[21] = 52;
			array51[22] = 1;
			array51[23] = 187;
			array51[32] = 80;
			array51[33] = 24;
			for (int num85 = 0; num85 < num83; num85++)
			{
				array51[num81 + num82 + num85] = (byte)(160 + num85);
			}
			byte[] array52 = new byte[num83];
			Buffer.BlockCopy(array51, num81 + num82, array52, 0, num83);
			array51[36] = 0;
			array51[37] = 0;
			byte[] array53 = new byte[12 + num82 + num83];
			array53[0] = array51[12];
			array53[1] = array51[13];
			array53[2] = array51[14];
			array53[3] = array51[15];
			array53[4] = array51[16];
			array53[5] = array51[17];
			array53[6] = array51[18];
			array53[7] = array51[19];
			array53[9] = 6;
			int num86 = num82 + num83;
			array53[10] = (byte)(num86 >> 8);
			array53[11] = (byte)(num86 & 0xFF);
			Buffer.BlockCopy(array51, num81, array53, 12, num86);
			ushort num87 = Checksum16(array53, 0, array53.Length);
			array51[36] = (byte)(num87 >> 8);
			array51[37] = (byte)(num87 & 0xFF);
			bool flag79 = HeaderChecksumOk(array51, 0, num81);
			Buffer.BlockCopy(array51, num81, array53, 12, num86);
			bool flag80 = Checksum16(array53, 0, array53.Length) == 0;
			bool flag81 = CorruptTcpChecksum(array51, num81, num82);
			bool flag82 = HeaderChecksumOk(array51, 0, num81);
			Buffer.BlockCopy(array51, num81, array53, 12, num86);
			bool flag83 = Checksum16(array53, 0, array53.Length) != 0;
			bool flag84 = SameSpan(array51, num81 + num82, array52, 0, num83);
			if (!flag81 || !flag79 || !flag80 || !flag82 || !flag83 || !flag84 || array51[32] != 80 || array51[33] != 24 || CorruptTcpChecksum(new byte[10], 20, 20) || CorruptTcpChecksum(new byte[40], 24, 20))
			{
				num++;
				stringBuilder.AppendLine("FAIL badsum: порча TCP-суммы сохраняет IP-сумму и payload");
			}
			else
			{
				stringBuilder.AppendLine("ok   badsum: IP-сумма остаётся верной, TCP-сумма портится, payload не меняется");
			}
			HashSet<uint> slash;
			List<uint[]> broad;
			IpsetSnapshot(out slash, out broad);
			try
			{
				ClearIpsetForTest();
				byte[] array54 = new byte[40]
				{
					69, 0, 0, 28, 0, 0, 0, 0, 0, 6,
					0, 0, 10, 0, 0, 1, 203, 0, 113, 5,
					0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
					0, 0, 0, 0, 0, 0, 0, 0, 0, 0
				};
				bool flag85 = IsTcpTarget("not-a-target.example", array54, 20);
				AddIpsetForTest(3405803776u, 24);
				bool flag86 = IsTcpTarget("not-a-target.example", array54, 20);
				byte[] array55 = (byte[])array54.Clone();
				array55[16] = 192;
				array55[17] = 168;
				array55[18] = 0;
				array55[19] = 5;
				bool flag87 = IsTcpTarget("not-a-target.example", array55, 20);
				byte[] array56 = (byte[])array54.Clone();
				array56[0] = 101;
				bool flag88 = IsTcpTarget("not-a-target.example", array56, 20);
				bool flag89 = IsTcpTarget("x", new byte[10], 0);
				byte[] array57 = new byte[64];
				array57[0] = 70;
				array57[2] = 0;
				array57[3] = 44;
				array57[9] = 6;
				array57[16] = 203;
				array57[17] = 0;
				array57[18] = 113;
				array57[19] = 9;
				bool flag90 = IsTcpTarget("not-a-target.example", array57, 24);
				bool flag91 = IsTcpTarget("not-a-target.example", array57, 20);
				AddIpsetForTest(3325256711u, 32);
				byte[] array58 = (byte[])array54.Clone();
				array58[16] = 198;
				array58[17] = 51;
				array58[18] = 100;
				array58[19] = 7;
				bool flag92 = IsTcpTarget("not-a-target.example", array58, 20);
				array58[19] = 8;
				bool flag93 = !IsTcpTarget("not-a-target.example", array58, 20);
				AddIpsetForTest(3325256832u, 25);
				array58[18] = 100;
				array58[19] = 200;
				bool flag94 = IsTcpTarget("not-a-target.example", array58, 20);
				array58[19] = 127;
				bool flag95 = !IsTcpTarget("not-a-target.example", array58, 20);
				string path = Path.Combine(Path.GetTempPath(), "zo-ipset-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
				File.WriteAllText(path, "1.2.3.4/abc\r\n1.2.3.4/\r\n1.2.3.4/33\r\n1.2.3.0/0\r\n1.2.3.4\r\n");
				try
				{
					LoadIpset(path);
					byte[] array59 = new byte[40]
					{
						69, 0, 0, 20, 0, 0, 0, 0, 0, 0,
						0, 0, 10, 9, 8, 7, 1, 2, 3, 5,
						0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
						0, 0, 0, 0, 0, 0, 0, 0, 0, 0
					};
					bool flag96 = IsTcpTarget("not-a-target.example", array59, 20);
					array59[19] = 4;
					bool flag97 = IsTcpTarget("not-a-target.example", array59, 20);
					string exDir = Path.Combine(Path.GetTempPath(), "zo-excl-" + Guid.NewGuid().ToString("N").Substring(0, 8));
					bool exHit = false;
					bool exMiss = false;
					bool exMedia = false;
					try
					{
						Directory.CreateDirectory(exDir);
						File.WriteAllText(Path.Combine(exDir, "list-exclude-user.txt"), "poecdn.com\r\ndiscord.media\r\n");
						LoadExcludeHosts(Path.Combine(exDir, "ipset-all.txt"));
						exHit = !IsTcpTarget("web.poecdn.com", array59, 20);
						exMiss = IsTcpTarget("other.example", array59, 20);
						exMedia = !IsTcpTarget("finland14051.discord.media", array59, 20);
					}
					catch
					{
					}
					finally
					{
						LoadExcludeHosts(null);
						try
						{
							Directory.Delete(exDir, true);
						}
						catch
						{
						}
					}
					if (exHit && exMiss && exMedia)
					{
						stringBuilder.AppendLine("ok   список исключений: хост из list-exclude-user не цель даже при совпадении ipset (включая *.discord.media)");
					}
					else
					{
						num++;
						stringBuilder.AppendLine("FAIL список исключений: исключённый хост всё ещё цель по ipset или исключение сработало лишним");
					}
					if (flag85 || !flag86 || flag87 || flag88 || flag89 || !flag90 || flag91 || !flag92 || !flag93 || !flag94 || !flag95 || flag96 || !flag97)
					{
						num++;
						stringBuilder.AppendLine("FAIL ipset/tcp: точность ipset (маски, версия IPv4, мусорные префиксы)");
					}
					else
					{
						stringBuilder.AppendLine("ok   ipset/tcp: цель по адресу, /24 и /25 точны, /32 не расширяется, мусорные префиксы отброшены");
					}
				}
				finally
				{
					try
					{
						File.Delete(path);
					}
					catch
					{
					}
				}
			}
			finally
			{
				IpsetRestore(slash, broad);
			}
			byte[] array60 = new byte[48];
			array60[0] = 69;
			array60[8] = 37;
			array60[9] = 17;
			array60[2] = (byte)(array60.Length >> 8);
			array60[3] = (byte)array60.Length;
			array60[4] = 171;
			array60[5] = 205;
			array60[12] = 10;
			array60[13] = 0;
			array60[14] = 0;
			array60[15] = 1;
			array60[16] = 203;
			array60[17] = 0;
			array60[18] = 113;
			array60[19] = 9;
			array60[20] = 48;
			array60[21] = 57;
			array60[22] = 31;
			array60[23] = 144;
			array60[24] = 0;
			array60[25] = 28;
			for (int num88 = 28; num88 < array60.Length; num88++)
			{
				array60[num88] = (byte)(64 + num88);
			}
			array60[26] = 19;
			array60[27] = 55;
			FillIpChecksum(array60, 20);
			byte[] b = (byte[])array60.Clone();
			byte[] array61 = BuildUdpFake(array60, (uint)array60.Length, 20);
			byte[] activeGame2 = Blobs.ActiveGame;
			int tplLen = 28 + ((activeGame2 == null) ? 0 : activeGame2.Length);
			bool flag98 = array61 != null && array61.Length == tplLen;
			bool flag99 = flag98 && SameSpan(array60, 20, array61, 20, 4);
			bool flag99b = flag98 && SameSpan(activeGame2, 0, array61, 28, activeGame2.Length);
			bool flag100 = flag98 && ((array61[24] << 8) | array61[25]) == array61.Length - 20 && array61[26] == 0 && array61[27] == 0;
			bool flag101 = flag98 && array61[4] == 0 && array61[5] == 0;
			bool flag102 = flag98 && array61[8] == 4;
			bool flag103 = flag98 && ((array61[2] << 8) | array61[3]) == array61.Length;
			bool flag104 = flag98 && Checksum16(array61, 0, 20) == 0;
			bool flag105 = SameSpan(array60, 0, b, 0, array60.Length);
			bool flag106 = BuildUdpFake(array60, 20u, 20) == null;
			bool flag107 = BuildUdpFake(array60, (uint)array60.Length, 8) == null;
			bool flag108 = BuildUdpFake(array60, (uint)(array60.Length + 10), 20) == null;
			bool flag109 = BuildUdpFake(array60, (uint)array60.Length, 64) == null;
			byte[] padPkt = new byte[20 + 8 + 1400];
			Buffer.BlockCopy(array60, 0, padPkt, 0, 28);
			int padPayload = 1200;
			padPkt[2] = (byte)((28 + padPayload) >> 8);
			padPkt[3] = (byte)(28 + padPayload);
			padPkt[24] = (byte)((8 + padPayload) >> 8);
			padPkt[25] = (byte)(8 + padPayload);
			uint padLen = PadUdp(padPkt, (uint)(28 + padPayload), new byte[80]);
			// без WinDivert-хелпера сумма не считается — тогда обязателен чистый откат
			bool padPadded = padLen == (uint)(28 + padPayload + UdpLenIncrement);
			bool padRolledBack = padLen == (uint)(28 + padPayload) && ((padPkt[2] << 8) | padPkt[3]) == 28 + padPayload && ((padPkt[24] << 8) | padPkt[25]) == 8 + padPayload;
			bool padOk = padPadded || padRolledBack;
			bool padLenOk = !padPadded || (((padPkt[2] << 8) | padPkt[3]) == (int)padLen && ((padPkt[24] << 8) | padPkt[25]) == (int)padLen - 20);
			bool padCsumOk = !padPadded || Checksum16(padPkt, 0, 20) == 0;
			if (!flag98 || !flag99 || !flag99b || !flag100 || !flag101 || !flag102 || !flag103 || !flag104 || !flag105 || !flag106 || !flag107 || !flag108 || !flag109 || !padOk || !padLenOk || !padCsumOk)
			{
				num++;
				stringBuilder.AppendLine("FAIL udp-unknown: подделка с ACTIVE_GAME (длины, порты, ip-id=0, TTL, суммы, границы)");
			}
			else
			{
				stringBuilder.AppendLine("ok   udp-unknown: подделка несёт ACTIVE_GAME, длины/порты целы, ip-id=0, TTL 4, исходник цел");
			}
			// ipfrag2: настоящие IPv4-фрагменты (offset от transport-заголовка, MF, длины, суммы, склейка)
			int fragPayload = 1200;
			byte[] fragPkt = new byte[20 + 8 + fragPayload];
			fragPkt[0] = 0x45;
			fragPkt[2] = (byte)(fragPkt.Length >> 8);
			fragPkt[3] = (byte)fragPkt.Length;
			fragPkt[8] = 64;
			fragPkt[9] = 17;
			fragPkt[20] = 0x30; fragPkt[21] = 0x39;
			fragPkt[22] = 0x0d; fragPkt[23] = 0x05;
			fragPkt[24] = (byte)((8 + fragPayload) >> 8);
			fragPkt[25] = (byte)(8 + fragPayload);
			for (int fi = 0; fi < fragPayload; fi++) fragPkt[28 + fi] = (byte)(fi * 7 + 3);
			byte[] fragFirst;
			byte[] fragSecond;
			bool fragBuilt = BuildUdpFrag2(fragPkt, fragPkt.Length, 20, 8, out fragFirst, out fragSecond);
			byte[] fragTmpA = null;
			byte[] fragTmpB = null;
			bool fragBadCut = !BuildUdpFrag2(fragPkt, fragPkt.Length, 20, 7, out fragTmpA, out fragTmpB);
			bool fragTooFar = !BuildUdpFrag2(fragPkt, fragPkt.Length, 20, fragPayload, out fragTmpA, out fragTmpB);
			bool fragSizes = fragBuilt && fragFirst.Length == 36 && fragSecond.Length == 20 + fragPayload - 8;
			bool fragMf = fragBuilt && (fragFirst[6] & 0x20) != 0 && fragFirst[7] == 0;
			// смещение второго фрагмента считается от начала UDP-заголовка: (8 + cut) / 8
			bool fragOffset = fragBuilt && fragSecond[6] == 0 && fragSecond[7] == 2;
			bool fragLengths = fragBuilt && ((fragFirst[2] << 8) | fragFirst[3]) == fragFirst.Length && ((fragSecond[2] << 8) | fragSecond[3]) == fragSecond.Length;
			bool fragUdpLen = fragBuilt && ((fragFirst[24] << 8) | fragFirst[25]) == 8 + fragPayload;
			bool fragSums = fragBuilt && Checksum16(fragFirst, 0, 20) == 0 && Checksum16(fragSecond, 0, 20) == 0;
			// сборка по offset: transport-поток = первый[20..] + второй[20..], перекрытий нет
			bool fragJoin = fragBuilt && SameSpan(fragFirst, 20, fragPkt, 20, 16) && SameSpan(fragSecond, 20, fragPkt, 36, fragPayload - 8);
			int fragOffsetBytes = fragBuilt ? ((fragSecond[6] & 0x1F) << 8 | fragSecond[7]) * 8 : -1;
			bool fragNoOverlap = fragBuilt && fragOffsetBytes == fragFirst.Length - 20;
			if (!fragBuilt || !fragBadCut || !fragTooFar || !fragSizes || !fragMf || !fragOffset || !fragLengths || !fragUdpLen || !fragSums || !fragJoin || !fragNoOverlap)
			{
				num++;
				stringBuilder.AppendLine("FAIL udp-frag2: built=" + fragBuilt + " badCut=" + fragBadCut + " tooFar=" + fragTooFar + " sizes=" + fragSizes + " mf=" + fragMf + " off=" + fragOffset + " len=" + fragLengths + " udpLen=" + fragUdpLen + " sums=" + fragSums + " join=" + fragJoin + " overlap=" + fragNoOverlap);
			}
			else
			{
				stringBuilder.AppendLine("ok   udp-frag2: IPv4-фрагменты собираются без перекрытия, offset от UDP-заголовка, payload склеивается побайтно");
			}
			// udplen: min/max — фильтр, а не зажим (zapret2)
			byte[] smallPkt = new byte[28 + 1199];
			Buffer.BlockCopy(array60, 0, smallPkt, 0, 28);
			smallPkt[2] = (byte)((28 + 1199) >> 8);
			smallPkt[3] = unchecked((byte)(28 + 1199));
			smallPkt[24] = (byte)((8 + 1199) >> 8);
			smallPkt[25] = unchecked((byte)(8 + 1199));
			uint smallLen = PadUdp(smallPkt, (uint)smallPkt.Length, new byte[80]);
			bool udpLenSkip = smallLen == (uint)smallPkt.Length && ((smallPkt[24] << 8) | smallPkt[25]) == 8 + 1199;
			if (!udpLenSkip)
			{
				num++;
				stringBuilder.AppendLine("FAIL udplen: нагрузка вне min..max должна пропускаться без изменения");
			}
			else
			{
				stringBuilder.AppendLine("ok   udplen: нагрузка 1199 б при min=1200 не трогается (фильтр, не зажим)");
			}
			// start/cutoff: бюджет обхода на поток (--dpi-desync-start/--dpi-desync-cutoff)
			byte[] cutPkt = new byte[40];
			cutPkt[0] = 0x45;
			cutPkt[2] = 0; cutPkt[3] = 40;
			cutPkt[9] = 6;
			cutPkt[12] = 10; cutPkt[13] = 0; cutPkt[14] = 0; cutPkt[15] = 1;
			cutPkt[16] = 1; cutPkt[17] = 2; cutPkt[18] = 3; cutPkt[19] = 4;
			cutPkt[20] = 0x04; cutPkt[21] = 0x57;
			cutPkt[22] = 0x01; cutPkt[23] = 0xBB;
			SetCutoffForTest(1, 2);
			bool cut1 = !CutoffAllows(cutPkt, 20, 20);
			bool cut2 = CutoffAllows(cutPkt, 20, 20);
			bool cut3 = CutoffAllows(cutPkt, 20, 20);
			bool cut4 = !CutoffAllows(cutPkt, 20, 20);
			byte[] cutPkt2 = (byte[])cutPkt.Clone();
			cutPkt2[21] = 0x58;
			bool cutOther = !CutoffAllows(cutPkt2, 20, 20);
			SetCutoffForTest(0, 0);
			bool cutOff = CutoffAllows(cutPkt, 20, 20) && CutoffAllows(cutPkt, 20, 20) && CutoffAllows(cutPkt, 20, 20);
			ResetCutoffForTest();
			if (!cut1 || !cut2 || !cut3 || !cut4 || !cutOther || !cutOff)
			{
				num++;
				stringBuilder.AppendLine("FAIL cutoff: start=" + cut1 + " in1=" + cut2 + " in2=" + cut3 + " after=" + cut4 + " otherFlow=" + cutOther + " disabled=" + cutOff);
			}
			else
			{
				stringBuilder.AppendLine("ok   cutoff: start пропускает, бюджет 2 обхода на поток, дальше отказ, чужой поток отдельно, 0/0 — без ограничения");
			}
			// разброс параметров: коридоры и полное отключение
			SetJitterForTest(true);
			bool jitterOn = JitterOn;
			int jitTtl = JitterTtl(15);
			int jitSplit = JitterSplit(4, 100);
			SetJitterForTest(false);
			bool jitterOff = JitterTtl(15) == 15 && JitterSplit(4, 100) == 4;
			SetJitterForTest(true);
			if (!jitterOn || !jitterOff || jitTtl < 14 || jitTtl > 16 || jitSplit < 4 || jitSplit > 6)
			{
				num++;
				stringBuilder.AppendLine("FAIL jitter: on=" + jitterOn + " off=" + jitterOff + " ttl=" + jitTtl + " split=" + jitSplit);
			}
			else
			{
				stringBuilder.AppendLine("ok   jitter: TTL ±1, сплит 0..+2, отключение возвращает базовые значения");
			}
			// волна: три разных хоста за минуту переключают семейство приёма
			ResetWaveForTest();
			NoteHostFail("wave-a.example");
			NoteHostFail("wave-b.example");
			bool waveBefore = !InWave;
			NoteHostFail("wave-c.example");
			bool waveAfter = InWave;
			bool waveSwitched = WaveTrick(1) != 1;
			string waveName = WaveFamily;
			ResetWaveForTest();
			bool waveCleared = !InWave;
			if (!waveBefore || !waveAfter || !waveSwitched || !waveCleared)
			{
				num++;
				stringBuilder.AppendLine("FAIL wave: before=" + waveBefore + " after=" + waveAfter + " switched=" + waveSwitched + " cleared=" + waveCleared);
			}
			else
			{
				stringBuilder.AppendLine("ok   wave: 3 хоста за минуту = волна, приём из другого семейства (" + waveName + "), сброс после");
			}			// udplen: границы min/max и знак increment (чистая функция, без WinDivert)
			int udpInc = UdpLenIncrement;
			bool udpIncPositive = udpInc > 0;
			bool udpLenMin = udpIncPositive && UdpLenPayload(UdpLenMin) == UdpLenMin + udpInc;
			bool udpLenMinLow = UdpLenPayload(UdpLenMin - 1) == -1;
			bool udpLenMax = udpIncPositive && UdpLenPayload(UdpLenMax) == UdpLenMax + udpInc;
			bool udpLenMaxHigh = UdpLenPayload(UdpLenMax + 1) == -1;
			bool udpLenInside = UdpLenPayload(UdpLenMin + 1) == UdpLenMin + 1 + udpInc;
			if (!udpIncPositive || !udpLenMin || !udpLenMinLow || !udpLenMax || !udpLenMaxHigh || !udpLenInside)
			{
				num++;
				stringBuilder.AppendLine("FAIL udplen: границы min=" + udpLenMin + " minLow=" + udpLenMinLow + " max=" + udpLenMax + " maxHigh=" + udpLenMaxHigh + " (inc=" + udpInc + ")");
			}
			else
			{
				stringBuilder.AppendLine("ok   udplen: min/max — фильтр, increment применяется только внутри диапазона");
			}
			string localNet = LocalNet;
			string storeDirOverride = StoreDirOverride;
			string text21 = Path.Combine(Path.GetTempPath(), "zo-net-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			string dirOverride2 = CustomStrategies.DirOverride;
			try
			{
				Directory.CreateDirectory(text21);
				StoreDirOverride = text21;
				CustomStrategies.DirOverride = text21;
				SetNetForTest("net-A");
				SetHostTrick("net-host.example", 3);
				bool flag110 = GetHostTrick("net-host.example") == 3;
				ReloadTricksForTest();
				bool flag111 = GetHostTrick("net-host.example") == 3;
				SetNetForTest("net-D");
				bool flag112 = !IsOffActive("net-host.example");
				SetNetForTest("");
				SetHostTrick("net-unknown.example", 3);
				bool flag113 = GetHostTrick("net-unknown.example") != 3;
				SetNetForTest("home|guest");
				SetHostTrick("net-pipe.example", 3);
				ReloadTricksForTest();
				string text22 = (File.Exists(Path.Combine(text21, "engine-tricks.txt")) ? File.ReadAllText(Path.Combine(text21, "engine-tricks.txt")) : "");
				bool flag114 = GetHostTrick("net-pipe.example") == 3 && text22.Contains("net-host|v2:home%7Cguest|net-pipe.example|");
				SetNetForTest("net-A");
				SetNetForTest("net-C");
				SetHostTrick("net-host.example", 2);
				bool flag115 = IsOffActive("net-host.example");
				SetNetForTest("net-A");
				bool flag116 = !IsOffActive("net-host.example");
				SetNetForTest("net-B");
				bool flag117 = GetHostTrick("net-host.example") != 3;
				string path2 = Path.Combine(text21, "engine-tricks.txt");
				bool flag118 = File.Exists(path2) && File.ReadAllText(path2).Contains("net-host|v2:net-A|net-host.example|");
				SetNetForTest("net-A");
				bool flag119 = !SetHostTrick("net-host.example", 3, "net-B");
				SetNetForTest("net-D");
				SetHostTrick("off-clear.example", 2);
				bool flag120 = IsOffActive("off-clear.example");
				int num89 = ClearOffRecords();
				bool flag121 = num89 >= 1 && !IsOffActive("off-clear.example");
				CustomStrategies.DirOverride = text21;
				CustomStrategy[] array62 = GenerateCustoms(1);
				int num90 = ((array62.Length > 0) ? CustomStrategies.Register(array62[0]) : (-1));
				int netVersion = NetVersion;
				bool flag122 = num90 >= 0 && !CustomStrategies.SetResult(num90, "net-ver.example", true, netVersion - 1);
				bool flag123 = num90 >= 0 && CustomStrategies.SetResult(num90, "net-ver.example", true, netVersion);
				string text23 = SidPart(null);
				string text24 = SidPart("");
				string text25 = SidPart("ssid?");
				string text26 = SidPart("a,b)c|d%e");
				bool flag124 = text23 == "w?" && text24 == "w:" && text25.StartsWith("w:", StringComparison.Ordinal) && text25 != text23;
				bool flag125 = text26.IndexOf(',') < 0 && text26.IndexOf(')') < 0 && text26.IndexOf('|') < 0 && text26.IndexOf('%') > 0;
				SetNetForTest("net-A");
				bool flag126 = false;
				if (CommitLearnForTest("dirty-off.example", 2, LocalNet))
				{
					FlushTricksForTest();
					string text27 = (File.Exists(TricksPathForTest) ? File.ReadAllText(TricksPathForTest) : "");
					flag126 = text27.Contains("net-host|v2:net-A|dirty-off.example|2|");
				}
				string text28 = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
				File.AppendAllLines(path2, new string[2]
				{
					"host|legacy-net.example|3|" + text28,
					"net-host|192.168.0.1 (Беспроводная сеть, 192.168.0.163, Home)|legacy-net.example|4|" + text28
				});
				ReloadTricksForTest();
				bool flag127 = GetHostTrick("legacy-net.example") == 3;
				if (!SetHostTrick("legacy-net.example", 6, LocalNet) || GetHostTrick("legacy-net.example") != 6)
				{
					flag127 = false;
				}
				SetNetForTest("net-A");
				if (!flag110 || !flag117 || !flag118 || !flag111 || !flag115 || !flag116 || !flag112 || !flag113 || !flag114 || !flag119 || !flag120 || !flag121 || !flag126 || !flag122 || !flag123 || !flag124 || !flag125 || !flag127)
				{
					num++;
					stringBuilder.AppendLine("FAIL net-host: same=" + flag110 + " other=" + flag117 + " saved=" + flag118 + " roundTrip=" + flag111 + " offSeen=" + flag115 + " offIsolated=" + flag116 + " offThird=" + flag112 + " unknownSkipped=" + flag113 + " pipe=" + flag114 + " wrongNet=" + flag119 + " offThirdSeen=" + flag120 + " offCleared=" + flag121 + " offDirty=" + flag126 + " staleRej=" + flag122 + " freshOk=" + flag123 + " sidUnique=" + flag124 + " sidEscaped=" + flag125 + " legacySkipped=" + flag127);
				}
				else
				{
					stringBuilder.AppendLine("ok   net-host: приём привязан к сети (в своей сети работает, в чужой начинаем заново) и пишется строкой net-host|<сеть>|<хост>|<приём>|<дата>");
				}
			}
			catch (Exception ex)
			{
				num++;
				stringBuilder.AppendLine("FAIL net-host: " + ex.Message);
			}
			finally
			{
				SetNetForTest(localNet);
				StoreDirOverride = storeDirOverride;
				CustomStrategies.DirOverride = dirOverride2;
				try
				{
					Directory.Delete(text21, true);
				}
				catch
				{
				}
			}
			// Приёмка убрана; осталась проверка сброса записей «без обхода» при старте движка.
			try
			{
				bool offClearOk;
				string offErr = null;
				string host2 = "off-clear.example";
				string localNet2 = LocalNet;
				string storeDirOverride2 = StoreDirOverride;
				string text29 = Path.Combine(Path.GetTempPath(), "zo-offclear-" + Guid.NewGuid().ToString("N").Substring(0, 8));
				try
				{
					Directory.CreateDirectory(text29);
					StoreDirOverride = Path.Combine(text29, "tricks");
					SetNetForTest("off-clear-net");
					SetHostTrick(host2, 2);
					bool wasOff = GetHostTrick(host2) == 2;
					int cleared = ClearOffRecords();
					offClearOk = wasOff && cleared >= 1 && !IsOffActive(host2);
				}
				catch (Exception ex2)
				{
					offClearOk = false;
					offErr = ex2.Message;
				}
				finally
				{
					StoreDirOverride = storeDirOverride2;
					SetNetForTest(localNet2);
					try
					{
						Directory.Delete(text29, true);
					}
					catch
					{
					}
				}
				if (LocalNet != localNet2)
				{
					offClearOk = false;
				}
				if (!offClearOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL сброс «без обхода»: запись не снялась" + ((offErr != null) ? (": " + offErr) : ""));
				}
				else
				{
					stringBuilder.AppendLine("ok   сброс «без обхода»: запись снимается стартом движка");
				}
			}
			catch (Exception ex3)
			{
				num++;
				stringBuilder.AppendLine("FAIL сброс «без обхода»: " + ex3.Message);
			}
			try
			{
				bool fwdOk = TricksterEngine.IsHotspotClient(0xC0A88943u) && TricksterEngine.IsHotspotClient(0xC0A88901u)
					&& !TricksterEngine.IsHotspotClient(0xC0A88A01u) && !TricksterEngine.IsHotspotClient(0xC0A888FFu)
					&& !TricksterEngine.IsHotspotClient(0x0A000001u);
				byte[] fake = new byte[40];
				fake[12] = 192; fake[13] = 168; fake[14] = 137; fake[15] = 67;
				fake[20] = 0xAB; fake[21] = 0x76;
				byte[] before = (byte[])fake.Clone();
				TricksterEngine.FwdCtxSetForTest(true, 0xC0A800A3u, 62310);
				TricksterEngine.PatchFwdNat(fake, 20);
				TricksterEngine.FwdCtxSetForTest(false, 0u, 0);
				fwdOk = fwdOk && fake[12] == 192 && fake[13] == 168 && fake[14] == 0 && fake[15] == 163
					&& fake[20] == 0xF3 && fake[21] == 0x66 && fake[0] == before[0] && fake[19] == before[19] && fake[22] == before[22];
				byte[] plain = (byte[])before.Clone();
				TricksterEngine.PatchFwdNat(plain, 20);
				fwdOk = fwdOk && plain[12] == 192 && plain[15] == 67 && plain[20] == 0xAB && plain[21] == 0x76;
				byte[] faddr = new byte[80];
				faddr[8] = 1; faddr[9] = 2; faddr[10] = 0x62; faddr[16] = 12;
				TricksterEngine.ApplyFwdAddr(faddr);
				fwdOk = fwdOk && faddr[8] == 0 && faddr[9] == 0 && faddr[10] == 0x62 && faddr[16] == 0 && faddr[79] == 0;
				TricksterEngine.FwdResetForTest();
				TricksterEngine.FwdAddFlowForTest("k1", 0x2A10C4E2u, 443, 0x12345678u);
				fwdOk = fwdOk && !TricksterEngine.FwdHasNatForTest("k1")
					&& !TricksterEngine.FwdLearnNat(0x2A10C4E2u, 443, 0xC0A800A3u, 62310, 0x12345679u)
					&& !TricksterEngine.FwdLearnNat(0x2A10C4E2u, 80, 0xC0A800A3u, 62310, 0x12345678u)
					&& TricksterEngine.FwdLearnNat(0x2A10C4E2u, 443, 0xC0A800A3u, 62310, 0x12345678u)
					&& TricksterEngine.FwdHasNatForTest("k1")
					&& !TricksterEngine.FwdHasNatForTest("k2");
				uint natIp2;
				int natPort2;
				fwdOk = fwdOk
					&& !TricksterEngine.FwdLearnNat(0x2A10C4E2u, 443, 0xC0A800A4u, 9999, 0x12345678u)
					&& TricksterEngine.FwdNatForTest("k1", out natIp2, out natPort2)
					&& natIp2 == 0xC0A800A3u && natPort2 == 62310;
				// граничные случаи подмены адреса
				TricksterEngine.PatchFwdNat(null, 20);
				byte[] shortBuf = new byte[10];
				TricksterEngine.FwdCtxSetForTest(true, 0xC0A800A3u, 62310);
				TricksterEngine.PatchFwdNat(shortBuf, 20);
				TricksterEngine.PatchFwdNat(shortBuf, 4);
				TricksterEngine.FwdCtxSetForTest(false, 0u, 0);
				TricksterEngine.ApplyFwdAddr(null);
				TricksterEngine.ApplyFwdAddr(new byte[10]);
				fwdOk = fwdOk && shortBuf[0] == 0 && shortBuf[9] == 0;
				// вытеснение таблицы: сначала старые необученные, затем самые старые обученные;
				// активные (свежие) потоки остаются, полной очистки нет
				TricksterEngine.FwdResetForTest();
				DateTime nowUtc = DateTime.UtcNow;
				for (int i = 0; i < 5; i++)
				{
					TricksterEngine.FwdSetFlowForTest("u" + i, 0x2A10C4E2u, 443, 1u, false, 0u, 0, nowUtc.AddSeconds(-60.0 - i));
				}
				for (int i = 0; i < 1030; i++)
				{
					TricksterEngine.FwdSetFlowForTest("l" + i, 0x2A10C4E2u, 443, 1u, true, 0xC0A800A3u, 62310 + i, nowUtc.AddSeconds(-i));
				}
				TricksterEngine.FwdSweepForTest();
				fwdOk = fwdOk && TricksterEngine.FwdCountForTest() == 768
					&& !TricksterEngine.FwdHasNatForTest("u0")
					&& TricksterEngine.FwdHasNatForTest("l0") && TricksterEngine.FwdHasNatForTest("l767")
					&& !TricksterEngine.FwdHasNatForTest("l768");
				TricksterEngine.FwdResetForTest();
				if (!fwdOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL точка доступа: адресация/научение NAT");
				}
				else
				{
					stringBuilder.AppendLine("ok   точка доступа: клиент 192.168.137.0/24, подмена адреса на NAT-пару, SYN-ACK учит пару");
				}
			}
			catch (Exception exFwd)
			{
				num++;
				stringBuilder.AppendLine("FAIL точка доступа: " + exFwd.Message);
			}
			string[] relayTargetsOld = _targets;
			try
			{
				bool relayOk = true;
				_targets = new string[] { "youtube.com", "googlevideo.com" };
				byte[] dnsQ = new byte[20 + 8 + 12 + 17 + 4];
				dnsQ[0] = 0x45; dnsQ[9] = 17;
				dnsQ[12] = 192; dnsQ[13] = 168; dnsQ[14] = 137; dnsQ[15] = 67;
				dnsQ[16] = 192; dnsQ[17] = 168; dnsQ[18] = 137; dnsQ[19] = 1;
				dnsQ[20] = 0x14; dnsQ[21] = 0xE9; dnsQ[22] = 0; dnsQ[23] = 53;
				dnsQ[28] = 0x12; dnsQ[29] = 0x34; dnsQ[30] = 1; dnsQ[33] = 1;
				int dp = 40;
				byte[] labels = new byte[] { 3, (byte)'w', (byte)'w', (byte)'w', 7, (byte)'y', (byte)'o', (byte)'u', (byte)'t', (byte)'u', (byte)'b', (byte)'e', 3, (byte)'c', (byte)'o', (byte)'m', 0 };
				Buffer.BlockCopy(labels, 0, dnsQ, dp, labels.Length);
				dp += labels.Length;
				dnsQ[dp + 1] = 1; dnsQ[dp + 3] = 1;
				int qLen = dp + 4;
				int respLen;
				string dnsHost;
				byte[] resp = TricksterEngine.BuildRelayDnsResponse(dnsQ, qLen, out respLen, out dnsHost);
				relayOk = resp != null && respLen == 12 + (labels.Length + 4) + 16 && dnsHost == "www.youtube.com"
					&& resp[7] == 1 && resp[respLen - 4] == 192 && resp[respLen - 3] == 168 && resp[respLen - 2] == 137 && resp[respLen - 1] == 1
					&& resp[respLen - 16 + 9] == 30;
				int aLen = respLen;
				// AAAA → NODATA (ANCOUNT=0), чтобы телефон шёл по IPv4
				byte[] dnsAAAA = (byte[])dnsQ.Clone();
				dnsAAAA[dp + 1] = 28;
				byte[] respAAAA = TricksterEngine.BuildRelayDnsResponse(dnsAAAA, qLen, out respLen, out dnsHost);
				relayOk = relayOk && respAAAA != null && respLen == 12 + (labels.Length + 4) && respAAAA[7] == 0 && dnsHost == "www.youtube.com";
				// IP/UDP-обёртка ответа: src 192.168.137.1:53 → dst = адрес телефона (src запроса), порт = sport запроса
				int pktLen;
				string pktHost;
				byte[] pkt = TricksterEngine.BuildRelayDnsPacket(dnsQ, qLen, out pktLen, out pktHost);
				relayOk = relayOk && pkt != null && pktLen == 20 + 8 + aLen && pktHost == "www.youtube.com"
					&& pkt[9] == 17
					&& pkt[2] == (byte)(pktLen >> 8) && pkt[3] == (byte)(pktLen & 0xFF)
					&& pkt[24] == (byte)((8 + aLen) >> 8) && pkt[25] == (byte)((8 + aLen) & 0xFF)
					&& pkt[12] == 192 && pkt[13] == 168 && pkt[14] == 137 && pkt[15] == 1
					&& pkt[16] == 192 && pkt[17] == 168 && pkt[18] == 137 && pkt[19] == 67
					&& pkt[20] == 0 && pkt[21] == 53 && pkt[22] == 0x14 && pkt[23] == 0xE9;
				// не наш домен — пропускаем
				byte[] otherLabels = new byte[] { 7, (byte)'e', (byte)'x', (byte)'a', (byte)'m', (byte)'p', (byte)'l', (byte)'e', 3, (byte)'c', (byte)'o', (byte)'m', 0 };
				byte[] dnsOther = new byte[40 + otherLabels.Length + 4];
				Buffer.BlockCopy(dnsQ, 0, dnsOther, 0, 40);
				Buffer.BlockCopy(otherLabels, 0, dnsOther, 40, otherLabels.Length);
				dnsOther[40 + otherLabels.Length + 1] = 1;
				dnsOther[40 + otherLabels.Length + 3] = 1;
				byte[] respOther = TricksterEngine.BuildRelayDnsResponse(dnsOther, dnsOther.Length, out respLen, out dnsHost);
				relayOk = relayOk && respOther == null;
				// обрезанный пакет — не падаем
				relayOk = relayOk && TricksterEngine.BuildRelayDnsResponse(dnsQ, 30, out respLen, out dnsHost) == null
					&& TricksterEngine.BuildRelayDnsResponse(null, 0, out respLen, out dnsHost) == null;
				// разбор SNI из ClientHello
				byte[] ch = new byte[128];
				int p = 0;
				ch[p++] = 0x16; ch[p++] = 0x03; ch[p++] = 0x01; ch[p++] = 0; ch[p++] = 0;
				ch[p++] = 1; ch[p++] = 0; ch[p++] = 0; ch[p++] = 0;
				p += 2 + 32;
				ch[p++] = 0;
				ch[p++] = 0; ch[p++] = 1;
				ch[p++] = 0;
				ch[p++] = 0;
				int extLenPos = p;
				p += 2;
				byte[] sniHost = Encoding.ASCII.GetBytes("rr1---sn-test.googlevideo.com");
				int sniExtDataLen = 2 + 1 + 2 + sniHost.Length;
				ch[p++] = 0; ch[p++] = 0;
				ch[p++] = (byte)(sniExtDataLen >> 8); ch[p++] = (byte)sniExtDataLen;
				ch[p++] = (byte)((3 + sniHost.Length) >> 8); ch[p++] = (byte)(3 + sniHost.Length);
				ch[p++] = 0;
				ch[p++] = (byte)(sniHost.Length >> 8); ch[p++] = (byte)sniHost.Length;
				Buffer.BlockCopy(sniHost, 0, ch, p, sniHost.Length);
				p += sniHost.Length;
				ch[extLenPos] = (byte)((p - 50) >> 8); ch[extLenPos + 1] = (byte)(p - 50);
				ch[3] = (byte)((p - 5) >> 8); ch[4] = (byte)(p - 5);
				string sni = TricksterEngine.ParseSniFromClientHello(ch, p);
				relayOk = relayOk && sni == "rr1---sn-test.googlevideo.com"
					&& TricksterEngine.ParseSniFromClientHello(ch, 10) == null
					&& TricksterEngine.ParseSniFromClientHello(null, 0) == null;
				// ClientHello, разбитый на две TLS-записи (телефон шлёт по MSS)
				byte[] recs = new byte[ch.Length + 10];
				int hsLen = p - 5;
				int cut = 60;
				recs[0] = 0x16; recs[1] = 0x03; recs[2] = 0x01;
				recs[3] = (byte)(cut >> 8); recs[4] = (byte)cut;
				Buffer.BlockCopy(ch, 5, recs, 5, cut);
				recs[5 + cut] = 0x16; recs[6 + cut] = 0x03; recs[7 + cut] = 0x01;
				recs[8 + cut] = (byte)((hsLen - cut) >> 8); recs[9 + cut] = (byte)(hsLen - cut);
				Buffer.BlockCopy(ch, 5 + cut, recs, 10 + cut, hsLen - cut);
				relayOk = relayOk && TricksterEngine.ParseSniFromRecords(recs, 10 + hsLen) == "rr1---sn-test.googlevideo.com"
					&& TricksterEngine.ParseSniFromRecords(ch, p) == "rr1---sn-test.googlevideo.com"
					&& TricksterEngine.ParseSniFromRecords(recs, 20) == null
					&& TricksterEngine.ParseSniFromRecords(null, 0) == null;
				// QR=1 (ответ) и чужой opcode не перехватываем
				byte[] dnsResp = (byte[])dnsQ.Clone();
				dnsResp[30] |= 0x80;
				relayOk = relayOk && TricksterEngine.BuildRelayDnsResponse(dnsResp, qLen, out respLen, out dnsHost) == null;
				byte[] dnsNotImp = (byte[])dnsQ.Clone();
				dnsNotImp[30] = (byte)((dnsNotImp[30] & ~0x78) | 0x08);
				relayOk = relayOk && TricksterEngine.BuildRelayDnsResponse(dnsNotImp, qLen, out respLen, out dnsHost) == null;
				// тип 65 (HTTPS) — NODATA, не редирект
				byte[] dnsHTTPS = (byte[])dnsQ.Clone();
				dnsHTTPS[dp + 1] = 65;
				byte[] respHTTPS = TricksterEngine.BuildRelayDnsResponse(dnsHTTPS, qLen, out respLen, out dnsHost);
				relayOk = relayOk && respHTTPS != null && respLen == 12 + (labels.Length + 4) && respHTTPS[7] == 0;
				// злые/рваные DNS: QDCOUNT=2, чужой класс, метка > 63, обрезанное имя
				byte[] dnsTwoQ = (byte[])dnsQ.Clone();
				dnsTwoQ[32] = 0;
				dnsTwoQ[33] = 2;
				relayOk = relayOk && TricksterEngine.BuildRelayDnsResponse(dnsTwoQ, qLen, out respLen, out dnsHost) == null;
				byte[] dnsClass2 = (byte[])dnsQ.Clone();
				dnsClass2[dp + 3] = 2;
				relayOk = relayOk && TricksterEngine.BuildRelayDnsResponse(dnsClass2, qLen, out respLen, out dnsHost) == null;
				byte[] dnsLongLabel = (byte[])dnsQ.Clone();
				dnsLongLabel[40] = 64;
				relayOk = relayOk && TricksterEngine.BuildRelayDnsResponse(dnsLongLabel, qLen, out respLen, out dnsHost) == null;
				relayOk = relayOk && TricksterEngine.BuildRelayDnsResponse(dnsQ, 46, out respLen, out dnsHost) == null;
				// злые/рваные SNI: длина записи 0 и за буфером, длина SNI за пределами расширения
				byte[] badRec0 = (byte[])recs.Clone();
				badRec0[3] = 0; badRec0[4] = 0;
				relayOk = relayOk && TricksterEngine.ParseSniFromRecords(badRec0, 10 + hsLen) == null;
				byte[] badRecBig = (byte[])recs.Clone();
				badRecBig[3] = 0xFF; badRecBig[4] = 0xFF;
				relayOk = relayOk && TricksterEngine.ParseSniFromRecords(badRecBig, 10 + hsLen) == null;
				byte[] badSni = (byte[])ch.Clone();
				badSni[p - sniHost.Length - 2] = 0xFF;
				badSni[p - sniHost.Length - 1] = 0xFF;
				relayOk = relayOk && TricksterEngine.ParseSniFromClientHello(badSni, p) == null;
				byte[] badExt = (byte[])ch.Clone();
				badExt[extLenPos] = 0; badExt[extLenPos + 1] = 5;
				relayOk = relayOk && TricksterEngine.ParseSniFromClientHello(badExt, p) == null;
				// цели релея
				relayOk = relayOk && TricksterEngine.RelayTargetHost("www.youtube.com")
					&& TricksterEngine.RelayTargetHost("rr1---sn-abc.googlevideo.com")
					&& !TricksterEngine.RelayTargetHost("notyoutube.com")
					&& !TricksterEngine.RelayTargetHost("example.com");
				if (!relayOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL релей: DNS-ответ/разбор SNI");
				}
				else
				{
					stringBuilder.AppendLine("ok   релей: DNS-ответ A=192.168.137.1 только для целей, AAAA=NODATA, IP/UDP-обёртка, разбор SNI ClientHello");
				}
			}
			catch (Exception exRelay)
			{
				num++;
				stringBuilder.AppendLine("FAIL релей: " + exRelay.Message);
			}
			finally
			{
				_targets = relayTargetsOld;
			}
			try
			{
				bool rstOk = true;
				string rstKey = "192.168.1.143:40000:142.251.150.119:443";
				string rstHost = "rr1---sn-selftest.googlevideo.com";
				string[] rstTargetsOld = _targets;
				lock (Sync)
				{
					RespBytes.Remove(rstKey);
					RstCount.Remove(rstHost);
					RstAt.Remove(rstHost);
				}
				rstOk = rstOk && !TricksterEngine.RstAfterServerData(rstKey) && !TricksterEngine.RstAfterServerData(null);
				lock (Sync)
				{
					RespBytes[rstKey] = 128;
				}
				rstOk = rstOk && TricksterEngine.RstAfterServerData(rstKey);
				try
				{
					_targets = new string[] { "googlevideo.com" };
					for (int ri = 0; ri < 3; ri++)
					{
						NoteReturnedRst(rstHost, rstKey);
					}
					lock (Sync)
					{
						rstOk = rstOk && !RstCount.ContainsKey(rstHost);
						RespBytes.Remove(rstKey);
					}
					// Положительный контроль: без данных сервера RST по-прежнему учитывается
					// (один RST — счётчик 1, без Failover).
					NoteReturnedRst(rstHost, rstKey);
					lock (Sync)
					{
						int rstN;
						rstOk = rstOk && RstCount.TryGetValue(rstHost, out rstN) && rstN == 1;
					}
				}
				finally
				{
					_targets = rstTargetsOld;
					lock (Sync)
					{
						RespBytes.Remove(rstKey);
						RstCount.Remove(rstHost);
						RstAt.Remove(rstHost);
					}
				}
				if (!rstOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL RST после данных: серверный RST на рабочем потоке не должен переключать приём");
				}
				else
				{
					stringBuilder.AppendLine("ok   RST после данных: RST на потоке, где сервер уже присылал данные, приём не переключает");
				}
			}
			catch (Exception exRst)
			{
				num++;
				stringBuilder.AppendLine("FAIL RST после данных: " + exRst.Message);
			}
			try
			{
				bool quicOk = true;
				byte[] udpPkt = new byte[44];
				udpPkt[0] = 0x45;
				udpPkt[3] = (byte)udpPkt.Length;
				udpPkt[8] = 64;
				udpPkt[9] = 17;
				udpPkt[12] = 192;
				udpPkt[13] = 168;
				udpPkt[14] = 137;
				udpPkt[15] = 67;
				udpPkt[16] = 172;
				udpPkt[17] = 217;
				udpPkt[18] = 112;
				udpPkt[19] = 4;
				udpPkt[20] = 0xD9;
				udpPkt[21] = 0x03;
				udpPkt[22] = 0x01;
				udpPkt[23] = 0xBB;
				udpPkt[24] = 0;
				udpPkt[25] = 24;
				int icmpLen;
				byte[] icmp = TricksterEngine.BuildFwdIcmpUnreachable(udpPkt, udpPkt.Length, 20, out icmpLen);
				quicOk = quicOk && icmp != null && icmpLen == 56 && icmp.Length == 56;
				if (icmp != null)
				{
					quicOk = quicOk && icmp[0] == 0x45 && icmp[8] == 64 && icmp[9] == 1 && icmp[20] == 3 && icmp[21] == 3;
					quicOk = quicOk && icmp[12] == 172 && icmp[13] == 217 && icmp[14] == 112 && icmp[15] == 4;
					quicOk = quicOk && icmp[16] == 192 && icmp[17] == 168 && icmp[18] == 137 && icmp[19] == 67;
					quicOk = quicOk && icmp[28] == 0x45 && icmp[36] == 64 && icmp[37] == 17 && icmp[48] == 0xD9 && icmp[49] == 0x03 && icmp[50] == 0x01 && icmp[51] == 0xBB;
					ushort ipSum = Checksum16(icmp, 0, 20);
					icmp[10] = (byte)(ipSum >> 8);
					icmp[11] = (byte)ipSum;
					ushort icmpSum = Checksum16(icmp, 20, icmpLen - 20);
					icmp[22] = (byte)(icmpSum >> 8);
					icmp[23] = (byte)icmpSum;
					quicOk = quicOk && Checksum16(icmp, 0, 20) == 0 && Checksum16(icmp, 20, icmpLen - 20) == 0;
				}
				int icmpLen2;
				quicOk = quicOk && TricksterEngine.BuildFwdIcmpUnreachable(null, 0, 20, out icmpLen2) == null;
				quicOk = quicOk && TricksterEngine.BuildFwdIcmpUnreachable(udpPkt, 24, 20, out icmpLen2) == null;
				try
				{
					TricksterEngine.AddIpsetForTest(0xACD97070u, 24);
					lock (Sync)
					{
						TargetIps.Add(0x1F0D4001u);
					}
					quicOk = quicOk && TricksterEngine.IsFwdQuicTarget(0xACD97070u) && TricksterEngine.IsFwdQuicTarget(0xACD970FFu);
					quicOk = quicOk && TricksterEngine.IsFwdQuicTarget(0x1F0D4001u);
					quicOk = quicOk && !TricksterEngine.IsFwdQuicTarget(0x08080808u) && !TricksterEngine.IsFwdQuicTarget(0xC0A88901u);
					// Интеграция с ProcessFwdUdp: цель отсекается (sendHandle=0 — без реальной отправки ICMP),
					// не-цель, фрагмент, другой порт и адрес самой точки доступа уходят в обычную пересылку.
					long quicBefore = TricksterEngine.HotspotForwardQuicDropped;
					quicOk = quicOk && TricksterEngine.ProcessFwdUdp(IntPtr.Zero, udpPkt, (uint)udpPkt.Length, new byte[80]);
					quicOk = quicOk && TricksterEngine.HotspotForwardQuicDropped == quicBefore + 1;
					byte[] udpOther = (byte[])udpPkt.Clone();
					udpOther[16] = 8;
					udpOther[17] = 8;
					udpOther[18] = 8;
					udpOther[19] = 8;
					quicOk = quicOk && !TricksterEngine.ProcessFwdUdp(IntPtr.Zero, udpOther, (uint)udpOther.Length, new byte[80]);
					byte[] udpFrag = (byte[])udpPkt.Clone();
					udpFrag[6] |= 0x20;
					quicOk = quicOk && !TricksterEngine.ProcessFwdUdp(IntPtr.Zero, udpFrag, (uint)udpFrag.Length, new byte[80]);
					byte[] udpPort = (byte[])udpPkt.Clone();
					udpPort[23] = 0xBC;
					quicOk = quicOk && !TricksterEngine.ProcessFwdUdp(IntPtr.Zero, udpPort, (uint)udpPort.Length, new byte[80]);
					byte[] udpSrc = (byte[])udpPkt.Clone();
					udpSrc[15] = 1;
					quicOk = quicOk && !TricksterEngine.ProcessFwdUdp(IntPtr.Zero, udpSrc, (uint)udpSrc.Length, new byte[80]);
					quicOk = quicOk && TricksterEngine.HotspotForwardQuicDropped == quicBefore + 1;
				}
				finally
				{
					TricksterEngine.ClearIpsetForTest();
					lock (Sync)
					{
						TargetIps.Remove(0x1F0D4001u);
					}
				}
				if (!quicOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL QUIC точки доступа: ICMP «порт недоступен» и выбор цели");
				}
				else
				{
					stringBuilder.AppendLine("ok   QUIC точки доступа: UDP/443 к цели — ICMP «порт недоступен» от адреса сервера, выбор цели по TargetIps/ipset");
				}
			}
			catch (Exception exQuic)
			{
				num++;
				stringBuilder.AppendLine("FAIL QUIC точки доступа: " + exQuic.Message);
			}
			try
			{
				string listsProblem = ListsAuto.SelfCheck();
				if (listsProblem != null)
				{
					num++;
					stringBuilder.AppendLine("FAIL списки: " + listsProblem);
				}
				else
				{
					stringBuilder.AppendLine("ok   списки: проверка Flowseal-списков, hosts, дополнение doh-hosts/doh-pins и SHA-256");
				}
			}
			catch (Exception exLists)
			{
				num++;
				stringBuilder.AppendLine("FAIL списки: " + exLists.Message);
			}
			string dirOverride4 = ShadowLearn.DirOverride;
			string localNet3 = LocalNet;
			string text34 = Path.Combine(Path.GetTempPath(), "zo-shadow-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			try
			{
				Directory.CreateDirectory(text34);
				ShadowLearn.DirOverride = text34;
				DateTime now = new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Local);
				ShadowLearn.ResetSession();
				bool flag132 = ShadowLearn.Due(now);
				ShadowLearn.NoteRun(now);
				bool flag133 = ShadowLearn.Due(now.AddMinutes(5.0));
				bool flag134 = ShadowLearn.Due(now.AddMinutes(10.0));
				int num92 = 0;
				for (int num93 = 0; num93 < ShadowLearn.DayBudget; num93++)
				{
					if (ShadowLearn.NoteProbe(now.AddMinutes(10 + num93)))
					{
						num92++;
					}
				}
				bool flag135 = ShadowLearn.NoteProbe(now.AddMinutes(84.0));
				bool flag136 = ShadowLearn.Due(now.AddMinutes(64.0));
				bool flag137 = ShadowLearn.NoteProbe(now.AddDays(1.0));
				bool flag138 = ShadowLearn.Due(now.AddDays(1.0)) && ShadowLearn.ProbesLeft(now.AddDays(1.0)) == ShadowLearn.DayBudget - 1;
				SetNetForTest("net-A");
				string localNet4 = LocalNet;
				SetNetForTest("net-B");
				string localNet5 = LocalNet;
				SetNetForTest("net-A");
				ShadowLearn.AddCandidate("learn.example", 5, localNet4);
				ShadowLearn.AddCandidate("learn.example", 5, localNet4);
				ShadowLearn.AddCandidate("learn.example", 6, localNet5);
				int[] array64 = ShadowLearn.CandidatesFor("learn.example", localNet4);
				ShadowLearn.Reload();
				int[] array65 = ShadowLearn.CandidatesFor("learn.example", localNet4);
				int[] array66 = ShadowLearn.CandidatesFor("learn.example", localNet5);
				if (!flag132)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: первый проход не разрешён");
				}
				else if (flag133)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: проход раньше 10 минут");
				}
				else if (!flag134)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: проход не разрешён через 10 минут");
				}
				else if (flag136)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: суточный бюджет не исчерпан");
				}
				else if (num92 != ShadowLearn.DayBudget || flag135)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: бюджет (" + num92 + " из " + ShadowLearn.DayBudget + ", сверх=" + flag135 + ")");
				}
				else if (!flag137 || !flag138)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: бюджет не сбрасывается на следующий день (" + flag137 + "/" + flag138 + ")");
				}
				else if (array64.Length != 1 || array64[0] != 5)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: свежий кандидат не виден без Reload (" + array64.Length + ")");
				}
				else if (array65.Length != 1 || array65[0] != 5 || array66.Length != 1 || array66[0] != 6 || ShadowLearn.Count() != 2 || ShadowLearn.CandidatesFor("other.example", localNet4).Length != 0)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: кандидаты (" + array65.Length + ", сеть B " + array66.Length + ", всего " + ShadowLearn.Count() + ")");
				}
				else if (CandidateAfterFail("learn.example", 1) != 5)
				{
					num++;
					stringBuilder.AppendLine("FAIL фон: откат не берёт запасного кандидата своей сети");
				}
				else
				{
					stringBuilder.AppendLine("ok   фон: интервал 10 мин, бюджет " + ShadowLearn.DayBudget + " в сутки (сброс на следующий день), кандидаты по сети без дублей, откат берёт запасной приём");
				}
				bool allModesBefore = AllModesEnabled;
				bool sabBefore2 = SabotageAllowed;
				try
				{
					SabotageAllowed = false;
					ShadowLearn.AddCandidate("ext.example", 15, localNet4);
					ShadowLearn.AddCandidate("ext.example", 13, localNet4);
					ShadowLearn.AddCandidate("ext.example", 8, localNet4);
					ShadowLearn.AddCandidate("ext.example", 9, localNet4);
					ShadowLearn.AddCandidate("ext.example", 10, localNet4);
					ShadowLearn.AddCandidate("ext.example", 11, localNet4);
					ShadowLearn.AddCandidate("ext.example", 12, localNet4);
					ShadowLearn.AddCandidate("ext.example", 16, localNet4);
					ShadowLearn.AddCandidate("ext.example", 17, localNet4);
					ShadowLearn.Reload();
					int[] extCands = ShadowLearn.CandidatesFor("ext.example", localNet4);
					AllModesEnabled = true;
					bool extOk = extCands.Length == 2 && extCands[0] == 15 && extCands[1] == 13 && CandidateAfterFail("ext.example", 1) == 15 && CandidateAfterFail("ext.example", 1, new int[] { 15 }) == 13 && CandidateAfterFail("ext.example", 1, new int[] { 15, 13 }) == -1;
					AllModesEnabled = false;
					extOk = extOk && CandidateAfterFail("ext.example", 1) == -1;
					if (!extOk)
					{
						num++;
						stringBuilder.AppendLine("FAIL фон: расширенные приёмы 13..15 как кандидаты (" + extCands.Length + ")");
					}
					else
					{
						stringBuilder.AppendLine("ok   фон: расширенные приёмы 13..15 — кандидаты в откате только при «Все режимы», 8..12/16/17 отброшены");
					}
					// Своя стратегия, не подошедшая в этой сети (NoteFailed), не должна возвращаться из отката
					string ownFailDirPrev = CustomStrategies.DirOverride;
					string ownFailDir = Path.Combine(Path.GetTempPath(), "zo-cs-" + Guid.NewGuid().ToString("N").Substring(0, 8));
					try
					{
						Directory.CreateDirectory(ownFailDir);
						CustomStrategies.DirOverride = ownFailDir;
						CustomStrategies.Reload();
						CustomStrategy ownFail = new CustomStrategy();
						ownFail.Cuts = "1";
						ownFail.Fakes = 1;
						ownFail.Fool = 1;
						int ownFailId = CustomStrategies.Register(ownFail);
						ShadowLearn.AddCandidate("ownfail.example", ownFailId, localNet4);
						ShadowLearn.Reload();
						bool ownFailTaken = ownFailId >= 100 && CandidateAfterFail("ownfail.example", 1) == ownFailId;
						bool ownFailNoted = CustomStrategies.NoteFailed(ownFail.Signature, localNet4);
						bool ownFailGone = ownFailNoted && CandidateAfterFail("ownfail.example", 1) == -1;
						if (!ownFailTaken || !ownFailGone)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: своя стратегия после отказа в сети осталась кандидатом отката");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: своя стратегия, не подошедшая в сети, не возвращается кандидатом отката");
						}
					}
					finally
					{
						CustomStrategies.DirOverride = ownFailDirPrev;
						CustomStrategies.Reload();
						try
						{
							Directory.Delete(ownFailDir, true);
						}
						catch
						{
						}
					}
					// семейный запасной вариант: у edge-хоста своих кандидатов нет — после встроенных
					// берём подтверждённую свою стратегию того же базового домена, чужие семьи не трогаем
					string famDirPrev = CustomStrategies.DirOverride;
					string famDir = Path.Combine(Path.GetTempPath(), "zo-cs-" + Guid.NewGuid().ToString("N").Substring(0, 8));
					try
					{
						Directory.CreateDirectory(famDir);
						CustomStrategies.DirOverride = famDir;
						CustomStrategies.Reload();
						CustomStrategy famOwn = new CustomStrategy();
						famOwn.Cuts = "1";
						famOwn.Fakes = 1;
						famOwn.Fool = 1;
						int famId = CustomStrategies.Register(famOwn);
						bool famVerified = famId >= 100 && CustomStrategies.SetResult(famId, "redirector.googlevideo.com", true);
						string famEdge = "rr6---sn-uxaxufvg0-n8me.googlevideo.com";
						int[] famIds = CustomStrategies.VerifiedFamilyIds(famEdge);
						bool famOk = famVerified && famIds.Length == 1 && famIds[0] == famId
							&& CustomStrategies.BaseDomain(famEdge) == "googlevideo.com"
							&& CustomStrategies.BaseDomain("redirector.googlevideo.com") == "googlevideo.com"
							&& CustomStrategies.BaseDomain("youtube.com") == "youtube.com"
							&& CustomStrategies.BaseDomain("www.youtube.com") == "youtube.com"
							&& CustomStrategies.BaseDomain("foo.co.uk") == "foo.co.uk"
							&& CustomStrategies.BaseDomain("bar.co.uk") == "bar.co.uk"
							&& CustomStrategies.BaseDomain("www.bbc.co.uk") == "bbc.co.uk"
							&& CustomStrategies.BaseDomain("127.0.0.1") == ""
							&& CustomStrategies.BaseDomain("10.0.0.1") == ""
							&& CustomStrategies.BaseDomain(".co.uk") == ".co.uk"
							&& CustomStrategies.BaseDomain("co.uk") == "co.uk"
							&& CustomStrategies.AppendConfirmedHost("", " a.example ") == "a.example"
							&& CustomStrategies.AppendConfirmedHost("a.example,www.youtube.com", "a.example") == "www.youtube.com,a.example"
							&& CustomStrategies.VerifiedFamilyIds("other.example").Length == 0
							&& CandidateAfterFail(famEdge, 1) == famId
							&& CandidateAfterFail(famEdge, 1, new int[] { famId }) == -1
							&& CandidateAfterFail("redirector.googlevideo.com", 1) == famId
							&& CandidateAfterFail("redirector.googlevideo.com", 1, new int[] { famId }) == -1;
						if (!famOk)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: семейный запасной вариант своих стратегий (" + famId + ", " + famIds.Length + ", " + CandidateAfterFail(famEdge, 1) + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: edge-хост без своих кандидатов берёт подтверждённую свою стратегию того же базового домена");
						}
						// тот же хост: точный кандидат не сохранился — семейный список всё равно отдаёт подтверждённую свою
						CustomStrategy famSame = new CustomStrategy();
						famSame.Cuts = "mid";
						famSame.Fakes = 1;
						famSame.Fool = 1;
						int famSameId = CustomStrategies.Register(famSame);
						bool famSameVerified = famSameId >= 100 && CustomStrategies.SetResult(famSameId, famEdge, true);
						bool famSameOk = famSameVerified && Array.IndexOf(CustomStrategies.VerifiedFamilyIds(famEdge), famSameId) >= 0
							&& CandidateAfterFail(famEdge, 1, new int[] { famId }) == famSameId;
						// повторная проверка на другом хосте не должна отнимать стратегию у прежней семьи
						bool famMoved = CustomStrategies.SetResult(famId, "www.youtube.com", true);
						bool famMovedOk = famMoved
							&& Array.IndexOf(CustomStrategies.VerifiedFamilyIds(famEdge), famId) >= 0
							&& Array.IndexOf(CustomStrategies.VerifiedFamilyIds("www.youtube.com"), famId) >= 0;
						// откат edge-хоста: подтверждённая своя для самого хоста (famSameId) выбирается
						// раньше семейной (famId) и раньше встроенных, попадает в FailChain.Tried и
						// больше не повторяется; следом один раз пробуется семейная; после исчерпания
						// своих и встроенных — «без обхода» (2)
						ResetWaveForTest();
						CommitLearnForTest(famEdge, 1, localNet4);
						lock (Sync)
						{
							FakeFailAt[famEdge] = DateTime.Now.AddMinutes(-11.0);
						}
						Failover(famEdge);
						int famFirst = GetHostTrick(famEdge);
						bool famTried = false;
						lock (Sync)
						{
							FailChainState famChain;
							if (FailChain.TryGetValue(famEdge, out famChain)) famTried = famChain.Tried.Contains(famSameId);
						}
						Failover(famEdge);
						int famSecond = GetHostTrick(famEdge);
						bool famRepeat = famSecond == famSameId;
						int famIdCount = famSecond == famId ? 1 : 0;
						for (int fi = 0; fi < 24 && GetHostTrick(famEdge) != 2; fi++)
						{
							Failover(famEdge);
							int nowTrick = GetHostTrick(famEdge);
							if (nowTrick == famSameId) famRepeat = true;
							if (nowTrick == famId) famIdCount++;
						}
						int famLast = GetHostTrick(famEdge);
						// отказ семейной стратегии в текущей сети исключает её из семейного списка
						bool famNoteFail = CustomStrategies.NoteFailed(famOwn.Signature, localNet4);
						bool famExcluded = famNoteFail && Array.IndexOf(CustomStrategies.VerifiedFamilyIds(famEdge), famId) < 0
							&& CandidateAfterFail(famEdge, 1) == famSameId
							&& CandidateAfterFail(famEdge, 1, new int[] { famSameId }) == -1;
						if (!famSameOk || !famMovedOk || famFirst != famSameId || famSecond != famId || !famTried || famRepeat || famIdCount != 1 || famLast != 2 || !famExcluded)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: семейный откат в Failover (" + famSameOk + ", " + famMovedOk + ", " + famFirst + ", " + famSecond + ", " + famTried + ", " + famRepeat + ", " + famIdCount + ", " + famLast + ", " + famExcluded + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: семейный откат edge-хоста выбирает свою для хоста, затем семейную, не повторяет их и исключает после отказа в сети");
						}
					}
					finally
					{
						CustomStrategies.DirOverride = famDirPrev;
						CustomStrategies.Reload();
						try
						{
							Directory.Delete(famDir, true);
						}
						catch
						{
						}
					}
					AllModesEnabled = true;
					ShadowLearn.AddCandidate("chain.example", 14, localNet4);
					ShadowLearn.Reload();
					CommitLearnForTest("chain.example", 15, localNet4);
					Failover("chain.example");
					int chain1 = GetHostTrick("chain.example");
					Failover("chain.example");
					int chain2 = GetHostTrick("chain.example");
					Failover("chain.example");
					int chain3 = GetHostTrick("chain.example");
					if (chain1 != 14 || chain2 != 2 || chain3 != 2)
					{
						num++;
						stringBuilder.AppendLine("FAIL фон: цепочка отказа 15→14→2 (" + chain1 + "→" + chain2 + "→" + chain3 + ")");
					}
					else
					{
						stringBuilder.AppendLine("ok   фон: цепочка отказа 15→14→2 — пройденные приёмы не повторяются");
					}
					// Своя стратегия, подтверждённая пробой на этом хосте в этой сети, выбирается
					// в откате раньше оставшихся встроенных приёмов (а не только когда они кончились)
					string prefDirPrev = CustomStrategies.DirOverride;
					string prefDir = Path.Combine(Path.GetTempPath(), "zo-cs-" + Guid.NewGuid().ToString("N").Substring(0, 8));
					try
					{
						Directory.CreateDirectory(prefDir);
						CustomStrategies.DirOverride = prefDir;
						CustomStrategies.Reload();
						CustomStrategy prefOwn = new CustomStrategy();
						prefOwn.Cuts = "1";
						prefOwn.Fakes = 1;
						prefOwn.Fool = 1;
						int prefId = CustomStrategies.Register(prefOwn);
						bool prefVerified = prefId >= 100 && CustomStrategies.SetResult(prefId, "pref.example", true);
						ShadowLearn.AddCandidate("pref.example", prefId, localNet4);
						ShadowLearn.Reload();
						ResetWaveForTest();
						CommitLearnForTest("pref.example", 0, localNet4);
						Failover("pref.example");
						int prefFirst = GetHostTrick("pref.example");
						Failover("pref.example");
						int prefSecond = GetHostTrick("pref.example");
						if (!prefVerified || prefFirst != prefId || prefSecond != 1)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: подтверждённая своя стратегия в откате (" + prefFirst + "→" + prefSecond + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: подтверждённая своя стратегия выбирается в откате раньше оставшихся встроенных приёмов");
						}
						// встроенный кандидат, стоящий первым в списке, не прячет подтверждённую свою
						ShadowLearn.AddCandidate("pref2.example", 5, localNet4);
						ShadowLearn.AddCandidate("pref2.example", prefId, localNet4);
						ShadowLearn.Reload();
						ResetWaveForTest();
						CommitLearnForTest("pref2.example", 0, localNet4);
						Failover("pref2.example");
						int pref2First = GetHostTrick("pref2.example");
						// волна уступает подтверждённой своей (семейство волны 0 → приём 0, текущий 1)
						ShadowLearn.AddCandidate("pref3.example", prefId, localNet4);
						ShadowLearn.Reload();
						ResetWaveForTest();
						NoteHostFail("wave-p1.example");
						NoteHostFail("wave-p2.example");
						NoteHostFail("wave-p3.example");
						bool prefWave = InWave && WaveTrick(1) != 1;
						CommitLearnForTest("pref3.example", 1, localNet4);
						Failover("pref3.example");
						int pref3First = GetHostTrick("pref3.example");
						ResetWaveForTest();
						if (!prefVerified || pref2First != prefId || !prefWave || pref3First != prefId)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: своя в откате против встроенного кандидата и волны (" + pref2First + ", " + prefWave + ", " + pref3First + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: своя в откате выбирается и когда встроенный кандидат первый в списке, и когда активна волна");
						}
						// ветка num2 == 2 (fake отказал повторно): подтверждённая своя тоже раньше встроенного кандидата
						ShadowLearn.AddCandidate("pref4.example", 5, localNet4);
						ShadowLearn.AddCandidate("pref4.example", prefId, localNet4);
						ShadowLearn.Reload();
						ResetWaveForTest();
						CommitLearnForTest("pref4.example", 1, localNet4);
						lock (Sync)
						{
							FakeFailAt["pref4.example"] = DateTime.Now.AddMinutes(-11.0);
						}
						Failover("pref4.example");
						int pref4First = GetHostTrick("pref4.example");
						if (pref4First != prefId)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: своя в откате при num2 == 2 (" + pref4First + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: своя в откате выбирается и при num2 == 2 (fake отказал повторно)");
						}
						// подтверждённая своя выбирается в откате и без кандидата в этой сети:
						// фоновая проба при работающем встроенном приёме подтверждённые формы не проверяет,
						// поэтому кандидата-своей в сети может не быть (28.12 youtube.com прошёл в живом
						// трафике 0→1→3→4→5→6→8→9→10→11→13→14, хотя своя для youtube.com была подтверждена)
						CustomStrategy pref5Own = new CustomStrategy();
						pref5Own.Cuts = "mid";
						pref5Own.Fakes = 2;
						pref5Own.Fool = 1;
						int pref5Id = CustomStrategies.Register(pref5Own);
						bool pref5Verified = pref5Id >= 100 && CustomStrategies.SetResult(pref5Id, "pref5.example", true);
						ResetWaveForTest();
						CommitLearnForTest("pref5.example", 0, localNet4);
						Failover("pref5.example");
						int pref5First = GetHostTrick("pref5.example");
						// и на другом хосте той же семьи — по VerifiedFamilyIds (точной своей у него нет)
						ResetWaveForTest();
						CommitLearnForTest("edge.pref5.example", 0, localNet4);
						Failover("edge.pref5.example");
						int pref5Edge = GetHostTrick("edge.pref5.example");
						// отказавшая в этой сети (NoteFailed) — не выбирается, идёт штатный переход 0→1
						ResetWaveForTest();
						CommitLearnForTest("dead.pref5.example", 0, localNet4);
						bool pref5Failed = pref5Verified && CustomStrategies.NoteFailed(pref5Own.Signature, localNet4);
						Failover("dead.pref5.example");
						int pref5Dead = GetHostTrick("dead.pref5.example");
						if (!pref5Verified || pref5First != pref5Id || pref5Edge != pref5Id || !pref5Failed || pref5Dead != 1)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: своя в откате без кандидата в сети (" + pref5First + ", " + pref5Edge + ", " + pref5Dead + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: подтверждённая своя выбирается в откате и без кандидата в сети — на хосте и в семье");
						}
						// активная неподтверждённая своя (current >= 100), прошедшая две фоновые пробы,
						// подтверждается в реестре (ConfirmOwnForHost) — иначе так и осталась бы Verified=false
						CustomStrategy pref6Own = new CustomStrategy();
						pref6Own.Cuts = "1,mid,mid+4";
						pref6Own.Fakes = 2;
						pref6Own.Fool = 3;
						int pref6Id = CustomStrategies.Register(pref6Own);
						bool pref6Fresh = pref6Id >= 100 && !CustomStrategies.IsVerifiedUsable(pref6Id);
						bool pref6BuiltIn = ConfirmOwnForHost(5, "pref6.example", localNet4, TricksterEngine.NetVersion);
						bool pref6WrongNet = !ConfirmOwnForHost(pref6Id, "pref6.example", localNet4 + "-other", TricksterEngine.NetVersion);
						bool pref6WrongVer = !ConfirmOwnForHost(pref6Id, "pref6.example", localNet4, TricksterEngine.NetVersion - 1);
						bool pref6StillFresh = pref6Fresh && !CustomStrategies.IsVerifiedUsable(pref6Id);
						bool pref6Confirmed = ConfirmOwnForHost(pref6Id, "pref6.example", localNet4, TricksterEngine.NetVersion);
						CustomStrategy pref6Stored = pref6Confirmed ? CustomStrategies.Get(pref6Id) : null;
						bool pref6Ok = pref6Fresh && pref6BuiltIn && pref6WrongNet && pref6WrongVer && pref6StillFresh && pref6Confirmed
							&& pref6Stored != null && pref6Stored.Verified && CustomStrategies.ConfirmedForHost(pref6Stored, "pref6.example")
							&& CustomStrategies.IsVerifiedUsable(pref6Id)
							&& Array.IndexOf(CustomStrategies.AutoTuneCustomIds("pref6.example"), pref6Id) >= 0;
						if (!pref6Ok)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: подтверждение активной неподтверждённой своей (" + pref6Id + ", " + pref6Fresh + ", " + pref6BuiltIn + ", " + pref6WrongNet + ", " + pref6WrongVer + ", " + pref6Confirmed + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: активная неподтверждённая своя подтверждается после двух проб (сеть и версия сети сверяются)");
						}
						// успешное подтверждение снимает прежние отметки отказа в сети и на хосте
						// (ревью DeepSeek 28.12.2026): иначе Verified=true, но стратегия остаётся невидимой
						CustomStrategy pref7Own = new CustomStrategy();
						pref7Own.Cuts = "mid+4";
						pref7Own.Fakes = 2;
						pref7Own.Fool = 1;
						int pref7Id = CustomStrategies.Register(pref7Own);
						bool pref7Marked = pref7Id >= 100 && CustomStrategies.NoteFailed(pref7Own.Signature, localNet4)
							&& CustomStrategies.NoteHostFailed(pref7Own.Signature, "pref7.example", localNet4);
						bool pref7Unusable = pref7Marked && !CustomStrategies.IsVerifiedUsable(pref7Id)
							&& Array.IndexOf(CustomStrategies.AutoTuneCustomIds("pref7.example"), pref7Id) < 0;
						bool pref7Confirmed = ConfirmOwnForHost(pref7Id, "pref7.example", localNet4, TricksterEngine.NetVersion);
						CustomStrategy pref7Stored = pref7Confirmed ? CustomStrategies.Get(pref7Id) : null;
						bool pref7Ok = pref7Unusable && pref7Confirmed && pref7Stored != null
							&& CustomStrategies.IsVerifiedUsable(pref7Id) && !CustomStrategies.IsFailed(pref7Own.Signature)
							&& !CustomStrategies.IsHostFailed(pref7Stored, "pref7.example")
							&& CustomStrategies.CurrentUsable(pref7Stored, "pref7.example")
							&& Array.IndexOf(CustomStrategies.AutoTuneCustomIds("pref7.example"), pref7Id) >= 0;
						if (!pref7Ok)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: подтверждение не снимает отметки отказа в сети и на хосте (" + pref7Id + ", " + pref7Marked + ", " + pref7Unusable + ", " + pref7Confirmed + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: подтверждение снимает прежние отметки отказа в сети и на хосте");
						}
						// сбой записи tried при снятии отметок: ClearFailMarks откатывает ключи и возвращает false,
						// а ConfirmOwnForHost не считает такой исход успехом (NIT DeepSeek 28.12.2026)
						CustomStrategy pref8Own = new CustomStrategy();
						pref8Own.Cuts = "1,mid+2";
						pref8Own.Fakes = 2;
						pref8Own.Fool = 1;
						int pref8Id = CustomStrategies.Register(pref8Own);
						bool pref8Marked = pref8Id >= 100 && CustomStrategies.NoteFailed(pref8Own.Signature, localNet4);
						// делаем запись tried невозможной: на месте файла — каталог (strategies.txt при этом пишется)
						string pref8Tried = Path.Combine(prefDir, "engine-strategies-tried.txt");
						bool pref8Blocked = false;
						bool pref8ClearFailed;
						try
						{
							File.Delete(pref8Tried);
							Directory.CreateDirectory(pref8Tried);
							pref8Blocked = true;
							pref8ClearFailed = !CustomStrategies.ClearFailMarks(pref8Id, "pref8.example", localNet4);
						}
						finally
						{
							if (pref8Blocked) { try { Directory.Delete(pref8Tried, true); } catch { } }
						}
						bool pref8Kept = pref8ClearFailed && CustomStrategies.IsFailed(pref8Own.Signature);
						bool pref8ConfirmFails;
						try
						{
							Directory.CreateDirectory(pref8Tried);
							pref8ConfirmFails = !ConfirmOwnForHost(pref8Id, "pref8.example", localNet4, TricksterEngine.NetVersion);
						}
						finally
						{
							try { Directory.Delete(pref8Tried, true); } catch { }
						}
						// после возврата каталога подтверждение проходит и снимает отметку
						bool pref8Confirmed = ConfirmOwnForHost(pref8Id, "pref8.example", localNet4, TricksterEngine.NetVersion);
						bool pref8Ok = pref8Marked && pref8Kept && pref8ConfirmFails && pref8Confirmed && !CustomStrategies.IsFailed(pref8Own.Signature)
							&& CustomStrategies.IsVerifiedUsable(pref8Id);
						if (!pref8Ok)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: сбой записи tried при подтверждении (" + pref8Id + ", " + pref8Marked + ", " + pref8ClearFailed + ", " + pref8Kept + ", " + pref8ConfirmFails + ", " + pref8Confirmed + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: сбой записи tried при снятии отметок — откат, подтверждение не засчитано");
						}
						// ResolveCurrentProbe — ветка ShadowLearnTick после двух успешных проб текущего приёма
						int rpCid;
						int rpFound;
						int rpBuiltIn = ResolveCurrentProbe(5, "rp.example", localNet4, TricksterEngine.NetVersion, out rpCid, out rpFound);
						bool rpBuiltInOk = rpBuiltIn == 0 && rpFound == 5 && rpCid == -1;
						int rpNet = ResolveCurrentProbe(pref6Id, "pref6.example", localNet4 + "-other", TricksterEngine.NetVersion, out rpCid, out rpFound);
						bool rpNetOk = rpNet == 1 && rpFound == -1 && rpCid == -1;
						int rpVer = ResolveCurrentProbe(pref6Id, "pref6.example", localNet4, TricksterEngine.NetVersion - 1, out rpCid, out rpFound);
						bool rpVerOk = rpVer == 2 && rpFound == -1 && rpCid == -1;
						int rpSave = ResolveCurrentProbe(999, "pref6.example", localNet4, TricksterEngine.NetVersion, out rpCid, out rpFound);
						bool rpSaveOk = rpSave == 3 && rpFound == -1 && rpCid == -1;
						int rpOk = ResolveCurrentProbe(pref6Id, "pref6.example", localNet4, TricksterEngine.NetVersion, out rpCid, out rpFound);
						bool rpOkOk = rpOk == 0 && rpFound == pref6Id && rpCid == pref6Id && CustomStrategies.IsVerifiedUsable(pref6Id);
						bool rpAllOk = rpBuiltInOk && rpNetOk && rpVerOk && rpSaveOk && rpOkOk;
						if (!rpAllOk)
						{
							num++;
							stringBuilder.AppendLine("FAIL фон: ResolveCurrentProbe (встроенный " + rpBuiltIn + ", сеть " + rpNet + ", версия " + rpVer + ", сохранение " + rpSave + ", своя " + rpOk + ", found " + rpFound + ", customId " + rpCid + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: ResolveCurrentProbe — встроенный, своя, смена сети/версии, сбой сохранения");
						}
					}
					finally
					{
						CustomStrategies.DirOverride = prefDirPrev;
						CustomStrategies.Reload();
						try
						{
							Directory.Delete(prefDir, true);
						}
						catch
						{
						}
					}
					ResetWaveForTest();
					CommitLearnForTest("hfs-fail.example", 0, localNet4);
					Failover("hfs-fail.example");
					int hfsNext = GetHostTrick("hfs-fail.example");
					ResetWaveForTest();
					CommitLearnForTest("fake-fail.example", 1, localNet4);
					Failover("fake-fail.example");
					int fakeNext = GetHostTrick("fake-fail.example");
					ResetWaveForTest();
					bool stayOk = NextTrickAfterFail(0, false, true, true) == 1 && NextTrickAfterFail(1, false, true, true) == 3 && NextUntriedTrick(0, false, true, true, new int[] { 0 }) == 1 && NextUntriedTrick(1, false, true, true, new int[] { 1 }) == 3 && hfsNext == 1 && fakeNext == 3;
					if (!stayOk)
					{
						num++;
						stringBuilder.AppendLine("FAIL фон: штатные переходы отказа 0→1 и 1→3 (" + hfsNext + "→" + fakeNext + ")");
					}
					else
					{
						stringBuilder.AppendLine("ok   фон: штатные переходы отказа 0→1 (hfs→fake) и 1→3 (fake→fake+multisplit+seqovl) не считаются пройденными");
					}
				}
				finally
				{
					AllModesEnabled = allModesBefore;
					SabotageAllowed = sabBefore2;
				}
			}
			catch (Exception ex4)
			{
				num++;
				stringBuilder.AppendLine("FAIL фон: " + ex4.Message);
			}
			finally
			{
				SetNetForTest(localNet3);
				ShadowLearn.DirOverride = dirOverride4;
				try
				{
					Directory.Delete(text34, true);
				}
				catch
				{
				}
			}
			int forcedVoiceTrick = ForcedVoiceTrick;
			string[] targets = _targets;
			string localNet6 = LocalNet;
			string storeDirOverride3 = StoreDirOverride;
			string text35 = Path.Combine(Path.GetTempPath(), "zo-voice-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			try
			{
				Directory.CreateDirectory(text35);
				StoreDirOverride = text35;
				_targets = new string[0];
				bool flag137 = NormalizeForcedVoiceTrick(0) == 2;
				bool flag138 = NormalizeForcedVoiceTrick(1) == 1 && NormalizeForcedVoiceTrick(2) == 2 && NormalizeForcedVoiceTrick(3) == 3 && NormalizeForcedVoiceTrick(4) == 4 && NormalizeForcedVoiceTrick(5) == 5 && NormalizeForcedVoiceTrick(6) == 6;
				bool flag139 = NormalizeForcedVoiceTrick(-1) == -1 && NormalizeForcedVoiceTrick(7) == -1 && NormalizeForcedVoiceTrick(12) == -1 && NormalizeForcedVoiceTrick(13) == -1;
				bool flag140 = false;
				ForcedVoiceTrick = 2;
				flag140 = ExternalForcedVoiceTrick() == 0;
				ForcedVoiceTrick = -1;
				bool flag141 = IsTarget("x.discord.media") && IsTarget("discord.media");
				ForcedVoiceTrick = 2;
				bool flag142 = IsTarget("x.discord.media");
				ForcedVoiceTrick = 4;
				bool flag143 = IsTarget("x.discord.media") && IsTarget("discord.media");
				bool flag144 = !IsTarget("gateway.discord.gg");
				bool tcpVoiceOk = IsTcpTarget("x.discord.media", null, 0) && IsTcpTarget("discord.media", null, 0) && !IsTcpTarget("gateway.discord.gg", null, 0);
				int trick;
				bool flag145 = VoiceForcedValue(out trick) && trick == 4;
				ForcedVoiceTrick = 13;
				bool flag146 = IsTarget("x.discord.media") && !VoiceForcedValue(out trick);
				ForcedVoiceTrick = 7;
				bool flag147 = IsTarget("x.discord.media") && !VoiceForcedValue(out trick);
				SetNetForTest("voice-test-net");
				CommitLearnForTest("voice.learn.discord.media", 3, LocalNet);
				ForcedVoiceTrick = 4;
				Failover("voice.learn.discord.media");
				int value;
				bool flag148 = TrickByHost.TryGetValue("voice.learn.discord.media", out value) && value == 3;
				Failover("x.discord.media");
				bool flag149 = !TrickByHost.ContainsKey("x.discord.media");
				ForcedVoiceTrick = -1;
				Failover("x.discord.media");
				bool flag150 = !TrickByHost.ContainsKey("x.discord.media");
				bool flag151 = !TrickByNetHost.ContainsKey(NetHostKey(LocalNet, "x.discord.media"));
				bool flag152 = !SetHostTrick("x.discord.media", 3, LocalNet);
				File.WriteAllLines(Path.Combine(StoreDirOverride, "engine-tricks.txt"), new string[2]
				{
					"host|x.discord.media|2|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"host|keep.example|4|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm")
				});
				LoadTricks();
				bool flag153 = !TrickByHost.ContainsKey("x.discord.media") && TrickByHost.ContainsKey("keep.example");
				TrickByHost.Remove("keep.example");
				TrickStamp.Remove("host|keep.example");
				File.WriteAllLines(Path.Combine(StoreDirOverride, "engine-tricks.txt"), new string[9]
				{
					"# epoch: 2",
					"host|discord.com|4|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"host|discord.gg|3|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"host|cdn.discordapp.com|0|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"host|keep.example|3|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"net-host|v2:voice-test-net|discord.com|4|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"host|discordapp.com|4|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"net-host|v2:voice-test-net|discordapp.net|4|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"net|142.250.0.0/24|3|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm")
				});
				LoadTricks();
				string migratedText = File.ReadAllText(Path.Combine(StoreDirOverride, "engine-tricks.txt"));
				bool discordMigratedOk = !TrickByHost.ContainsKey("discord.com") && !TrickByHost.ContainsKey("discord.gg") && TrickByHost.ContainsKey("cdn.discordapp.com") && TrickByHost["cdn.discordapp.com"] == 0 && TrickByHost.ContainsKey("keep.example") && TrickByHost["keep.example"] == 3 && !TrickByNetHost.ContainsKey(NetHostKey(LocalNet, "discord.com")) && !TrickByHost.ContainsKey("discordapp.com") && !TrickByNetHost.ContainsKey(NetHostKey(LocalNet, "discordapp.net")) && TrickByNet.ContainsKey("142.250.0.0/24") && TrickByNet["142.250.0.0/24"] == 3;
				bool discordEpochOk = migratedText.IndexOf("# epoch: 3", StringComparison.Ordinal) >= 0 && migratedText.IndexOf("host|discord.com|4", StringComparison.Ordinal) < 0 && migratedText.IndexOf("host|discord.gg|3", StringComparison.Ordinal) < 0 && migratedText.IndexOf("net-host|v2:voice-test-net|discord.com", StringComparison.Ordinal) < 0 && migratedText.IndexOf("host|discordapp.com|4", StringComparison.Ordinal) < 0 && migratedText.IndexOf("net-host|v2:voice-test-net|discordapp.net", StringComparison.Ordinal) < 0;
				string[] snapDefault = TrickSnapshot();
				string[] snapFull = TrickSnapshot(true);
				bool snapDefaultHidesHfs = Array.IndexOf(snapDefault, "приём: cdn.discordapp.com → hostfakesplit") < 0;
				bool snapFullShowsHfs = Array.IndexOf(snapFull, "приём: cdn.discordapp.com → hostfakesplit") >= 0;
				bool snapFullKeepsNet = Array.IndexOf(snapFull, "подсеть: 142.250.0.0/24 → fake+multisplit+seqovl") >= 0;
				TrickByHost.Remove("cdn.discordapp.com");
				TrickByHost.Remove("keep.example");
				TrickStamp.Remove("host|cdn.discordapp.com");
				TrickStamp.Remove("host|keep.example");
				TrickByNet.Remove("142.250.0.0/24");
				TrickStamp.Remove("net|142.250.0.0/24");
				if (!flag137)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: внешний 0 не равен «без обхода»");
				}
				else if (!flag138 || !flag139)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: набор 1..6 или отсечение значений");
				}
				else if (!flag140)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: 0 не переживает запись в реестр");
				}
				else if (!tcpVoiceOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: IsTcpTarget не пускает медиа к десинку или пускает gateway");
				}
				else if (!flag141 || !flag142 || !flag144)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: медиа перестало быть целью или gateway стало целью");
				}
				else if (!flag143 || !flag145)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: приём не делает медиа целью");
				}
				else if (!flag146 || !flag147)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: значение вне набора снимает запрет");
				}
				else if (!flag148 || !flag149 || !flag150 || !flag151 || !flag152 || !flag153)
				{
					num++;
					stringBuilder.AppendLine("FAIL голос-приём: Failover меняет приём при override или учит медиа");
				}
				else
				{
					stringBuilder.AppendLine("ok   голос-приём: медиа — цель всегда, 0 = без обхода и переживает запись, набор 1..6, вне набора приём не применяется, медиа не учится ни при override, ни в автоподборе, отсекается писателем и не загружается");
				if (!discordMigratedOk || !discordEpochOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL приёмы Discord: старые записи epoch 2 не мигрированы (данные=" + discordMigratedOk + ", файл=" + discordEpochOk + ")");
				}
				else
				{
					stringBuilder.AppendLine("ok   приёмы Discord: старые записи epoch 2 с приёмом ≠ 0 отброшены, 0 и чужие хосты сохранены, файл переписан в epoch 3");
				}
				if (!snapDefaultHidesHfs || !snapFullShowsHfs || !snapFullKeepsNet)
				{
					num++;
					stringBuilder.AppendLine("FAIL снимок приёмов: hostfakesplit (0) не виден в TrickSnapshot(true)");
				}
				else
				{
					stringBuilder.AppendLine("ok   снимок приёмов: hostfakesplit скрыт в обычном снимке и виден в TrickSnapshot(true), подсети на месте");
				}
				}
			}
			catch (Exception ex5)
			{
				num++;
				stringBuilder.AppendLine("FAIL голос-приём: " + ex5.Message);
			}
			finally
			{
				_targets = targets;
				ForcedVoiceTrick = forcedVoiceTrick;
				StoreDirOverride = storeDirOverride3;
				SetNetForTest(localNet6);
				try
				{
					Directory.Delete(text35, true);
				}
				catch
				{
				}
			}
			byte[] array67 = new byte[52]
			{
				69, 0, 0, 52, 0, 0, 0, 0, 64, 6,
				0, 0, 192, 168, 0, 2, 142, 250, 0, 1,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				0, 0
			};
			int num94 = 20;
			array67[num94] = 192;
			array67[num94 + 1] = 0;
			array67[num94 + 2] = 1;
			array67[num94 + 3] = 187;
			array67[num94 + 12] = 128;
			array67[num94 + 13] = 2;
			array67[num94 + 14] = 5;
			array67[num94 + 15] = 180;
			array67[num94 + 20] = 1;
			array67[num94 + 21] = 1;
			array67[num94 + 22] = 3;
			array67[num94 + 23] = 3;
			array67[num94 + 24] = 7;
			array67[num94 + 25] = 0;
			bool wssizeOn = WssizeOn;
			int wssizeWindow = WssizeWindow;
			int wssizeScale = WssizeScale;
			AddIpsetForTest(2398748673u, 24);
			bool lockTaken4 = false;
			HashSet<string> wsFlows = default(HashSet<string>);
			try
			{
				Monitor.Enter(wsFlows = WsFlows, ref lockTaken4);
				WsFlows.Clear();
			}
			finally
			{
				if (lockTaken4)
				{
					Monitor.Exit(wsFlows);
				}
			}
			WssizeOn = true;
			WssizeWindow = 65535;
			WssizeScale = 6;
			byte[] wsCopy = (byte[])array67.Clone();
			bool flag154 = MaybeApplyWssize(array67, (uint)array67.Length, new byte[80], 20, 32);
			byte[] wsAfter = (byte[])array67.Clone();
			int num95 = (array67[34] << 8) | array67[35];
			int num96 = array67[44];
			WssizeOn = false;
			bool flag155 = MaybeApplyWssize(array67, (uint)array67.Length, new byte[80], 20, 32);
			WssizeOn = wssizeOn;
			WssizeWindow = wssizeWindow;
			WssizeScale = wssizeScale;
			ClearIpsetForTest();
			bool lockTaken5 = false;
			try
			{
				Monitor.Enter(wsFlows = WsFlows, ref lockTaken5);
				WsFlows.Clear();
			}
			finally
			{
				if (lockTaken5)
				{
					Monitor.Exit(wsFlows);
				}
			}
			bool num97;
			if (!flag154)
			{
				if (num95 == 1460)
				{
					num97 = num96 == 7 && SameSpan(wsCopy, 0, array67, 0, array67.Length);
					goto IL_7491;
				}
			}
			else if (num95 == 65535)
			{
				num97 = num96 == 6;
				goto IL_7491;
			}
			goto IL_74a4;
			IL_7538:
			bool allBefore = AllModesEnabled;
			bool sabBefore = SabotageAllowed;
			bool ordOk = false;
			bool normOk = false;
			try
			{
				AllModesEnabled = true;
				SabotageAllowed = false;
				ordOk = NextTrickAfterFail(0, false, true, true) == 1 && NextTrickAfterFail(6, false, true, true) == 8 && NextTrickAfterFail(11, false, true, true) == 13 && NextTrickAfterFail(13, false, true, true) == 14 && NextTrickAfterFail(14, false, true, true) == 15 && NextTrickAfterFail(15, false, true, true) == 2 && NextTrickAfterFail(16, false, true, true) == 0;
				SabotageAllowed = true;
				ordOk = ordOk && NextTrickAfterFail(11, false, true, true) == 13 && NextTrickAfterFail(15, false, true, true) == 12 && NextTrickAfterFail(12, false, true, true) == 2 && NextTrickAfterFail(16, false, true, true) == 0;
				AllModesEnabled = false;
				ordOk = ordOk && NextTrickAfterFail(0, false, true, true) == 1 && NextTrickAfterFail(6, false, true, true) == 2;
				normOk = NormalizeTrick(7) == 1 && NormalizeTrick(8) == 1 && NormalizeTrick(13) == 1 && NormalizeTrick(16) == 1 && NormalizeTrick(105) == 105;
				AllModesEnabled = true;
				SabotageAllowed = false;
				normOk = normOk && NormalizeTrick(8) == 8 && NormalizeTrick(13) == 13 && NormalizeTrick(16) == 16 && NormalizeTrick(17) == 1;
			}
			finally
			{
				AllModesEnabled = allBefore;
				SabotageAllowed = sabBefore;
			}
			if (!ordOk || !normOk)
			{
				num++;
				stringBuilder.AppendLine("FAIL порядок по тумблерам: AllModes/Sabotage и нормализация приёмов");
			}
			else
			{
				stringBuilder.AppendLine("ok   порядок по тумблерам: без AllModes 0→1 и 6→2, с ним 6→8, 11→13 и 15→2, с sabotage 15→12; 16 вне автоперебора → 0; 7, 8, 13, 16 без тумблера → fake, 17→1, custom ≥100 цел");
			}

			bool chainAllOk = false;
			try
			{
				AllModesEnabled = true;
				SabotageAllowed = true;
				int chainAllCur = 0;
				bool chainHas16 = false;
				bool chainHas12 = false;
				for (int c = 0; c < 32; c++)
				{
					int chainAllNext = NextTrickAfterFail(chainAllCur, false, true, true);
					if (chainAllNext == chainAllCur) break;
					if (chainAllNext == 16) chainHas16 = true;
					if (chainAllNext == 12) chainHas12 = true;
					if (chainAllNext == 2) { chainAllOk = !chainHas16 && chainHas12; break; }
					chainAllCur = chainAllNext;
				}
			}
			finally
			{
				AllModesEnabled = allBefore;
				SabotageAllowed = sabBefore;
			}
			if (!chainAllOk)
			{
				num++;
				stringBuilder.AppendLine("FAIL автоперебор всех режимов: цепочка должна закончиться «без обхода» и не выбирать 16 (середина хоста)");
			}
			else
			{
				stringBuilder.AppendLine("ok   автоперебор всех режимов: 0→…→15→12→2, 16 (hostfakesplit середины хоста) пропущен");
			}

			int chainCount = 0;
			int chainCur = 0;
			bool chainOk = true;
			for (int c = 0; c < 32; c++)
			{
				int chainNext = NextTrickAfterFail(chainCur, false, true, true);
				if (chainNext == chainCur)
				{
					chainOk = false;
					break;
				}
				chainCount++;
				if (chainNext == 2)
				{
					break;
				}
				chainCur = chainNext;
			}
			if (!chainOk || chainCount != 6)
			{
				num++;
				stringBuilder.AppendLine("FAIL перебор приёмов: цепочка оборвалась на " + chainCount);
			}
			else
			{
				stringBuilder.AppendLine("ok   перебор приёмов: " + chainCount + " режимов по порядку, затем «без обхода»");
			}

			byte[] fakePkt = new byte[60];
			fakePkt[0] = 69;
			fakePkt[3] = 60;
			fakePkt[12] = 10;
			fakePkt[16] = 1;
			fakePkt[19] = 2;
			fakePkt[28] = 0;
			fakePkt[29] = 0;
			fakePkt[30] = 3;
			fakePkt[31] = 232;
			fakePkt[32] = 160;
			fakePkt[40] = 1;
			fakePkt[41] = 1;
			fakePkt[42] = 8;
			fakePkt[43] = 10;
			fakePkt[44] = 0;
			fakePkt[45] = 0;
			fakePkt[46] = 19;
			fakePkt[47] = 136;
			bool ackOk = ApplyFakeAckDrop(fakePkt, 20, 66000);
			uint ackVal = (uint)((fakePkt[28] << 24) | (fakePkt[29] << 16) | (fakePkt[30] << 8) | fakePkt[31]);
			bool tsOk = SetTcpTimestampMax(fakePkt, 20, 40);
			bool tsMax = fakePkt[44] == 255 && fakePkt[45] == 255 && fakePkt[46] == 255 && fakePkt[47] == 255;
			bool blobOk = Blobs.TlsGoogle2 != null && Blobs.TlsGoogle2.Length >= 500 && Blobs.TlsGoogle3 != null && Blobs.TlsGoogle3.Length >= 500;
			if (ackOk && ackVal == unchecked((uint)(1000 - 66000)) && tsOk && tsMax && blobOk)
			{
				stringBuilder.AppendLine("ok   подделка: сдвиг ack, максимальный TSval, заготовки tls_google2/3 на месте");
			}
			else
			{
				num++;
				stringBuilder.AppendLine("FAIL подделка: ack=" + ackVal + " (" + ackOk + "), ts=" + tsOk + "/" + tsMax + ", блобы=" + blobOk);
			}

			stringBuilder.AppendLine((num == 0) ? "ИТОГ: всё в порядке" : ("ИТОГ: ошибок " + num));
			return stringBuilder.ToString();
			IL_7491:
			if (!num97 || flag155 || !SameSpan(wsAfter, 0, array67, 0, array67.Length))
			{
				goto IL_74a4;
			}
			stringBuilder.AppendLine("ok   wssize: окно 65535, scale 6, тумблер выключен — не трогает");
			goto IL_7538;
			IL_74a4:
			num++;
			stringBuilder.AppendLine("FAIL wssize: правка " + flag154 + ", окно " + num95 + ", scale " + num96 + ", выкл=" + flag155);
			goto IL_7538;
		}

		private static bool SameSpan(byte[] a, int aOff, byte[] b, int bOff, int len)
		{
			if (a == null || b == null)
			{
				return false;
			}
			if (len <= 0 || aOff < 0 || bOff < 0)
			{
				return false;
			}
			if (aOff + len > a.Length || bOff + len > b.Length)
			{
				return false;
			}
			for (int i = 0; i < len; i++)
			{
				if (a[aOff + i] != b[bOff + i])
				{
					return false;
				}
			}
			return true;
		}

		private static uint ReadU32(byte[] p, int at)
		{
			return (uint)((p[at] << 24) | (p[at + 1] << 16) | (p[at + 2] << 8) | p[at + 3]);
		}
    }
}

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
				// 2.31.2: перечитывание файла отметки хоста не стирает (это память сеанса); сбрасывает их только явный ClearSession
				CustomStrategies.Reload();
				bool ownHostFailedReload = CustomStrategies.IsHostFailed(CustomStrategies.Get(ownAutoIdA), "www.example.org")
					&& CustomStrategies.AutoTuneCustomIds("www.example.org").Length == 1;
				StrategyState.ClearSession();
				bool ownHostFailedCleared = !CustomStrategies.IsHostFailed(CustomStrategies.Get(ownAutoIdA), "www.example.org")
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
				else if (!ownHostFailedFilter || !ownHostFailedFamily || !ownHostFailedReload || !ownHostFailedCleared || !ownHostFailedOtherNet)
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
				// единое состояние уже есть — убираем его, чтобы Load перечитал старый файл приёмов (сценарий миграции)
				string stateNet = Path.Combine(text21, StrategyState.StateFileName);
				if (File.Exists(stateNet)) File.Delete(stateNet);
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
			// 2.31.0: единое состояние (engine-state.txt) — одна запись, старые файлы только снимки
			try
			{
				bool stOk = false;
				string stErr = null;
				string stNetBefore = LocalNet;
				string stDirBefore = StoreDirOverride;
				string stDir = Path.Combine(Path.GetTempPath(), "zo-state-" + Guid.NewGuid().ToString("N").Substring(0, 8));
				try
				{
					Directory.CreateDirectory(stDir);
					StoreDirOverride = stDir;
					StrategyState.Load();
					SetNetForTest("state-net-A");
					string stNet = LocalNet;
					CustomStrategy stSpec = new CustomStrategy();
					stSpec.Cuts = "1,mid+3";
					stSpec.Fakes = 2;
					stSpec.Fool = 2;
					int stId = CustomStrategies.Register(stSpec);
					bool stReg = stId >= 100 && CustomStrategies.Get(stId) != null;
					bool stFailed = CustomStrategies.NoteFailed(stSpec.Signature, stNet);
					bool stHostFailed = CustomStrategies.NoteHostFailed(stSpec.Signature, "state.example", stNet);
					bool stLearned = CommitLearnForTest("state.example", 3, stNet);
					FlushTricksForTest();
					bool stCand = ShadowLearn.AddCandidate("state.example", 5, stNet);
					string stStatePath = Path.Combine(stDir, StrategyState.StateFileName);
					string stStateText = File.Exists(stStatePath) ? File.ReadAllText(stStatePath) : "";
					bool stSections = stStateText.Contains("[own]") && stStateText.Contains("[tried]") && stStateText.Contains("[tricks]") && stStateText.Contains("[candidates]")
						&& stStateText.Contains(stId + "|" + stSpec.Signature + "|") && stStateText.Contains(stNet + "|state.example|5|");
					bool stSnapshots = File.Exists(Path.Combine(stDir, "engine-strategies.txt")) && File.Exists(Path.Combine(stDir, "engine-strategies-tried.txt"))
						&& File.Exists(Path.Combine(stDir, "engine-tricks.txt")) && File.Exists(Path.Combine(stDir, "engine-candidates.txt"));
					lock (StrategyState.Gate)
					{
						StrategyState.FailChain["state.example"] = new StrategyState.FailChainState();
					}
					ShadowLearn.Reload();
					bool stSessionKept = false;
					lock (StrategyState.Gate) { stSessionKept = StrategyState.FailChain.ContainsKey("state.example"); }
					bool stHostFailedKept = CustomStrategies.IsHostFailed(stSpec, "state.example");   // 2.31.2: перечитывание файла не стирает память отказов на хосте
					StrategyState.ClearSession();
					bool stSessionCleared = false;
					lock (StrategyState.Gate) { stSessionCleared = !StrategyState.FailChain.ContainsKey("state.example"); }
					bool stHostFailedCleared = !CustomStrategies.IsHostFailed(stSpec, "state.example");
					// файл состояния потерян — Load читает снимки старых файлов и мигрирует их с резервной копией
					File.Delete(stStatePath);
					ReloadTricksForTest();
					bool stRestored = CustomStrategies.Get(stId) != null && GetHostTrick("state.example") == 3 && CustomStrategies.IsFailed(stSpec.Signature)
						&& ShadowLearn.Count() == 1 && File.Exists(stStatePath) && File.Exists(Path.Combine(stDir, "engine-tricks.txt.bak-2.31.0"));
					// файл состояния повреждён — данные всё равно поднимаются из снимков
					try { File.Delete(stStatePath + ".bak"); } catch { }   // 2.31.2: убираем .bak, чтобы проверить именно путь снимков
					File.WriteAllText(stStatePath, "мусор");
					ReloadTricksForTest();
					bool stCorruptFallback = CustomStrategies.Get(stId) != null && GetHostTrick("state.example") == 3;
					// 2.31.1: файл с верным заголовком, но обрезанный (только секция [own]) — частично не принимается, данные из снимков
					File.WriteAllText(stStatePath, "# Trickster state v1\r\n[own]\r\n" + stId + "|" + stSpec.Signature + "|state.example|2026-12-28|1\r\n");
					ReloadTricksForTest();
					bool stTruncFallback = CustomStrategies.Get(stId) != null && GetHostTrick("state.example") == 3 && ShadowLearn.Count() == 1;
					// 2.31.2: SetResult(ok) при ошибке записи откатывает все три поля (Host/Date/Verified), а не только Verified
					CustomStrategy stOwnBefore = CustomStrategies.Get(stId);
					string stOwnHost = stOwnBefore.Host;
					string stOwnDate = stOwnBefore.Date;
					bool stOwnVer = stOwnBefore.Verified;
					File.Delete(stStatePath);
					Directory.CreateDirectory(stStatePath);
					bool stSetOkFailed = !CustomStrategies.SetResult(stId, "state.example", true);
					CustomStrategy stOwnAfter = CustomStrategies.Get(stId);
					bool stSetRollback = stSetOkFailed && stOwnAfter != null && stOwnAfter.Host == stOwnHost && stOwnAfter.Date == stOwnDate && stOwnAfter.Verified == stOwnVer;
					Directory.Delete(stStatePath);
					// 2.31.2: state повреждён, снимков нет — данные поднимаются из последней целой копии engine-state.txt.bak
					File.WriteAllText(stStatePath, stStateText);
					CommitLearnForTest("state.bak.example", 3, stNet);
					FlushTricksForTest();
					string[] stSnaps = new string[] { "engine-strategies.txt", "engine-strategies-tried.txt", "engine-tricks.txt", "engine-candidates.txt" };
					string[] stSnapSaved = new string[stSnaps.Length];
					for (int si = 0; si < stSnaps.Length; si++)
					{
						string sp = Path.Combine(stDir, stSnaps[si]);
						stSnapSaved[si] = File.Exists(sp) ? File.ReadAllText(sp) : null;
						if (File.Exists(sp)) File.Delete(sp);
					}
					File.WriteAllText(stStatePath, "# Trickster state v1\r\nмусор\r\n");
					ReloadTricksForTest();
					bool stBakFallback = CustomStrategies.Get(stId) != null && GetHostTrick("state.example") == 3 && ShadowLearn.Count() == 1;
					for (int si = 0; si < stSnaps.Length; si++)
					{
						if (stSnapSaved[si] != null) File.WriteAllText(Path.Combine(stDir, stSnaps[si]), stSnapSaved[si]);
					}
					// 2.31.3 (ревью DeepSeek): state испорчен, но целы и .bak (предыдущее поколение A), и все четыре
					// снимка (текущее поколение B) — читаются снимки, а не .bak: последние изменения не теряются
					ReloadTricksForTest();
					bool stSnapshotsNewer = GetHostTrick("state.bak.example") == 3 && GetHostTrick("state.example") == 3 && ShadowLearn.Count() == 1;
					// 2.31.4 (ревью DeepSeek): снимки пишутся best-effort и могут отстать от state/.bak. Два успешных
					// сохранения при заблокированной записи снимков (каталоги на месте *.tmp): state получает
					// поколение N+2, .bak — N+1, снимки остаются N. При порче state читается более новое поколение
					// из .bak, а не устаревшие снимки.
					string[] stTmpBlock = new string[] { "engine-strategies.txt.tmp", "engine-strategies-tried.txt.tmp", "engine-tricks.txt.tmp", "engine-candidates.txt.tmp" };
					for (int si = 0; si < stTmpBlock.Length; si++) Directory.CreateDirectory(Path.Combine(stDir, stTmpBlock[si]));
					CommitLearnForTest("state.snap1.example", 3, stNet);
					FlushTricksForTest();
					CommitLearnForTest("state.snap2.example", 3, stNet);
					FlushTricksForTest();
					File.WriteAllText(stStatePath, "# Trickster state v1\r\nмусор\r\n");
					ReloadTricksForTest();
					bool stBakNewer = GetHostTrick("state.snap1.example") == 3 && GetHostTrick("state.snap2.example") != 3 && GetHostTrick("state.example") == 3;
					// 2.31.4 (ревью DeepSeek, MINOR): state удалён, снимки старого поколения, .bak новее — читается .bak
					File.Delete(stStatePath);
					ReloadTricksForTest();
					bool stNoStateBak = GetHostTrick("state.snap1.example") == 3 && GetHostTrick("state.snap2.example") != 3 && GetHostTrick("state.example") == 3;
					// 2.31.4 (ревью DeepSeek, MINOR): state удалён, один снимок испорчен — тоже читается .bak
					string stTricksSnap = Path.Combine(stDir, "engine-tricks.txt");
					string stTricksSaved = File.Exists(stTricksSnap) ? File.ReadAllText(stTricksSnap) : null;
					File.WriteAllText(stTricksSnap, "host|мусор\r\n");
					ReloadTricksForTest();
					bool stNoStateBadSnap = GetHostTrick("state.snap1.example") == 3 && GetHostTrick("state.example") == 3;
					if (stTricksSaved != null) File.WriteAllText(stTricksSnap, stTricksSaved);
					// 2.31.4 (ревью DeepSeek, NIT): поколение long.MaxValue не принимается (следующая запись ушла бы в минус)
					File.WriteAllText(stStatePath, "# Trickster state v1\r\n# gen: 9223372036854775807\r\n[own]\r\n[tried]\r\n[tricks]\r\n[candidates]\r\n");
					ReloadTricksForTest();
					bool stGenOverflow = CustomStrategies.Get(stId) != null && GetHostTrick("state.example") == 3;
					// 2.31.4 (ревью Kimi/DeepSeek, NIT): сохранение из состояния с поколением MaxGen не переполняет счётчик
					FlushTricksForTest();
					string stMaxSaved = File.Exists(stStatePath) ? File.ReadAllText(stStatePath) : "";
					int stGenPos = stMaxSaved.IndexOf("# gen:", StringComparison.Ordinal);
					int stGenEnd = stGenPos >= 0 ? stMaxSaved.IndexOf('\n', stGenPos) : -1;
					if (stGenPos >= 0 && stGenEnd > stGenPos)
					{
						File.WriteAllText(stStatePath, stMaxSaved.Substring(0, stGenPos) + "# gen: 9223372036854775806" + stMaxSaved.Substring(stGenEnd));
						ReloadTricksForTest();
					}
					CommitLearnForTest("state.maxgen.example", 3, stNet);
					FlushTricksForTest();
					string stMaxText = File.Exists(stStatePath) ? File.ReadAllText(stStatePath) : "";
					bool stGenMaxSave = stMaxText.IndexOf("# gen: 9223372036854775806", StringComparison.Ordinal) >= 0 && stMaxText.IndexOf("# gen: 9223372036854775807", StringComparison.Ordinal) < 0;
					ReloadTricksForTest();
					bool stGenMaxReload = GetHostTrick("state.maxgen.example") == 3 && ShadowLearn.Count() == 1;
					for (int si = 0; si < stTmpBlock.Length; si++) Directory.Delete(Path.Combine(stDir, stTmpBlock[si]));
					// 2.31.1: деструктивные операции при ошибке записи оставляют состояние dirty — следующий Flush доносит изменение
					File.Delete(stStatePath);
					Directory.CreateDirectory(stStatePath);   // каталог на месте файла состояния — запись невозможна
					int stReset = StrategyState.ResetLearnedTricks();
					bool stResetMem = stReset >= 1 && GetHostTrick("state.example") != 3;
					Directory.Delete(stStatePath);
					FlushTricksForTest();
					ReloadTricksForTest();
					bool stResetDisk = GetHostTrick("state.example") != 3 && ShadowLearn.Count() == 1;
					CommitLearnForTest("state.example", 3, stNet);
					FlushTricksForTest();
					File.Delete(stStatePath);
					Directory.CreateDirectory(stStatePath);
					StrategyState.ForgetHostTrick("state.example");
					bool stForgetMem = GetHostTrick("state.example") != 3;
					Directory.Delete(stStatePath);
					FlushTricksForTest();
					ReloadTricksForTest();
					bool stForgetDisk = GetHostTrick("state.example") != 3;
					SetHostTrick("state.off.example", 2, stNet);
					lock (StrategyState.Gate)
					{
						StrategyState.TrickStamp["host|state.off.example"] = DateTime.Now.AddMinutes(-40);
						StrategyState.TrickStamp["nh|" + StrategyState.NetHostKey(stNet, "state.off.example")] = DateTime.Now.AddMinutes(-40);
					}
					File.Delete(stStatePath);
					Directory.CreateDirectory(stStatePath);
					StrategyState.DropExpiredOff();
					bool stExpiredMem = GetHostTrick("state.off.example") != 2;
					Directory.Delete(stStatePath);
					FlushTricksForTest();
					ReloadTricksForTest();
					bool stExpiredDisk = GetHostTrick("state.off.example") != 2;
					SetHostTrick("state.off2.example", 2, stNet);
					File.Delete(stStatePath);
					Directory.CreateDirectory(stStatePath);
					int stCleared = StrategyState.ClearOffRecords();
					bool stOffMem = stCleared >= 1 && GetHostTrick("state.off2.example") != 2;
					Directory.Delete(stStatePath);
					FlushTricksForTest();
					ReloadTricksForTest();
					bool stOffDisk = GetHostTrick("state.off2.example") != 2;
					// 2.31.2: старый трёхпольный формат кандидатов (host|trick|date) в engine-state.txt читается
					File.WriteAllText(stStatePath, "# Trickster state v1\r\n[own]\r\n[tried]\r\n[tricks]\r\n[candidates]\r\nyoutube.com|3|2026-12-12\r\n");
					ReloadTricksForTest();
					bool stLegacyCand = ShadowLearn.Count() == 1;
					bool stDirtyOk = stResetMem && stResetDisk && stForgetMem && stForgetDisk && stExpiredMem && stExpiredDisk && stOffMem && stOffDisk;
					stOk = stReg && stFailed && stHostFailed && stHostFailedKept && stHostFailedCleared && stLearned && stCand && stSections && stSnapshots && stSessionKept && stSessionCleared && stRestored && stCorruptFallback && stTruncFallback && stSetRollback && stBakFallback && stSnapshotsNewer && stBakNewer && stNoStateBak && stNoStateBadSnap && stGenOverflow && stGenMaxSave && stGenMaxReload && stLegacyCand && stDirtyOk;
					if (!stOk)
					{
						stErr = "reg=" + stReg + " failed=" + stFailed + " hostFailed=" + stHostFailed + "/" + stHostFailedKept + "/" + stHostFailedCleared + " learned=" + stLearned + " cand=" + stCand + " sections=" + stSections + " snapshots=" + stSnapshots + " sessionKept=" + stSessionKept + " sessionCleared=" + stSessionCleared + " restored=" + stRestored + " corrupt=" + stCorruptFallback + " trunc=" + stTruncFallback + " setRollback=" + stSetRollback + " bak=" + stBakFallback + " snapshotsNewer=" + stSnapshotsNewer + " bakNewer=" + stBakNewer + " noStateBak=" + stNoStateBak + " noStateBadSnap=" + stNoStateBadSnap + " genOverflow=" + stGenOverflow + " genMaxSave=" + stGenMaxSave + "/" + stGenMaxReload + " legacyCand=" + stLegacyCand + " reset=" + stResetMem + "/" + stResetDisk + " forget=" + stForgetMem + "/" + stForgetDisk + " expired=" + stExpiredMem + "/" + stExpiredDisk + " off=" + stOffMem + "/" + stOffDisk;
					}
				}
				catch (Exception exSt)
				{
					stErr = exSt.Message;
				}
				finally
				{
					try
					{
						if (Directory.Exists(stDir))
						{
							foreach (string stFile in Directory.GetFiles(stDir)) File.Delete(stFile);
						}
						StrategyState.Load();
					}
					catch
					{
					}
					StoreDirOverride = stDirBefore;
					SetNetForTest(stNetBefore);
					try { Directory.Delete(stDir, true); } catch { }
				}
				if (!stOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL состояние: " + stErr);
				}
				else
				{
					stringBuilder.AppendLine("ok   состояние: единый engine-state.txt, снимки старых файлов, миграция с резервной копией, сеансовая память, восстановление из снимков и .bak (поколения: снимки новее .bak и .bak новее снимков), повтор записи после сбоя");
				}
			}
			catch (Exception exState)
			{
				num++;
				stringBuilder.AppendLine("FAIL состояние: " + exState.Message);
			}
			// 2.31.5: успех приёма — пошедший поток, а не первый байт сервера
			try
			{
				bool smOk = false;
				string smErr = null;
				string smNetBefore = LocalNet;
				string smDirBefore = StoreDirOverride;
				string smDir = Path.Combine(Path.GetTempPath(), "zo-stream-" + Guid.NewGuid().ToString("N").Substring(0, 8));
				try
				{
					Directory.CreateDirectory(smDir);
					StoreDirOverride = smDir;
					StrategyState.Load();
					StrategyMetrics.Clear();
					SetNetForTest("stream-net");
					ResetWaveForTest();
					string smNet = LocalNet;
					long smOk0 = DiagStreamOk;
					long smStall0 = DiagStreamStalled;
					long smShort0 = DiagStreamShort;
					byte[] smPkt = new byte[65536];
					byte[] smHead = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 5000\r\n\r\n");
					byte[] smSmallHead = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 300\r\n\r\n");
					lock (Sync)
					{
						StreamReset();
						HandledHosts.Clear();
						HandledAt.Clear();
						HandledHosts["sm1"] = "stream.ok.example";
						HandledAt["sm1"] = DateTime.UtcNow;
						smPkt[0] = 0x48;
						StreamServer("sm1", smPkt, 0, 100, false, 40001, 1000u, DateTime.UtcNow.Ticks);
					}
					bool smFirst = StreamTrackedCount == 1 && DiagStreamOk == smOk0;
					lock (Sync)
					{
						StreamServer("sm1", smPkt, 0, StreamOkBytes - 100, false, 40001, 1100u, DateTime.UtcNow.Ticks);
					}
					bool smVolume = DiagStreamOk == smOk0 + 1 && StreamTrackedCount == 0;
					// Content-Length: заголовок разбирает сам поток, тело считается без заголовков
					lock (Sync)
					{
						HandledHosts["sm2"] = "stream.len.example";
						HandledAt["sm2"] = DateTime.UtcNow;
						Buffer.BlockCopy(smHead, 0, smPkt, 0, smHead.Length);
						StreamServer("sm2", smPkt, 0, smHead.Length + 1000, false, 40002, 2000u, DateTime.UtcNow.Ticks);
						smPkt[0] = 0x48;
						StreamServer("sm2", smPkt, 0, 3999, false, 40002, 2000u + (uint)(smHead.Length + 1000), DateTime.UtcNow.Ticks);
					}
					bool smLength = DiagStreamOk == smOk0 + 1 && StreamTrackedCount == 1;
					lock (Sync)
					{
						StreamServer("sm2", smPkt, 0, 100, false, 40002, 2000u + (uint)(smHead.Length + 1000) + 3999u, DateTime.UtcNow.Ticks);
					}
					bool smLength2 = DiagStreamOk == smOk0 + 2 && StreamTrackedCount == 0;
					lock (Sync)
					{
						HandledHosts["sm3"] = "stream.fin.example";
						HandledAt["sm3"] = DateTime.UtcNow;
						StreamServer("sm3", smPkt, 0, 600, false, 40003, 3000u, DateTime.UtcNow.Ticks);
						StreamServer("sm3", smPkt, 0, 600, true, 40003, 3600u, DateTime.UtcNow.Ticks);
					}
					bool smFin = DiagStreamOk == smOk0 + 3;
					lock (Sync)
					{
						HandledHosts["sm4"] = "stream.fin-short.example";
						HandledAt["sm4"] = DateTime.UtcNow;
						StreamServer("sm4", smPkt, 0, 100, true, 40004, 4000u, DateTime.UtcNow.Ticks);
					}
					bool smFinShort = DiagStreamShort == smShort0 + 1 && DiagStreamOk == smOk0 + 3;
					// короткий ответ с Content-Length и FIN в одном пакете подтверждается: заголовок разобран раньше оценки
					lock (Sync)
					{
						HandledHosts["sm4b"] = "stream.small.example";
						HandledAt["sm4b"] = DateTime.UtcNow;
						Buffer.BlockCopy(smSmallHead, 0, smPkt, 0, smSmallHead.Length);
						StreamServer("sm4b", smPkt, 0, smSmallHead.Length + 300, true, 40008, 5000u, DateTime.UtcNow.Ticks);
					}
					bool smSmallCL = DiagStreamOk == smOk0 + 4 && DiagStreamShort == smShort0 + 1;
					// ретрансмиссия сервера не добавляет байты (MAJOR DeepSeek 29.12.2026): тот же seq дважды — не успех
					bool smRetrans = false;
					bool smRetransOk = false;
					lock (Sync)
					{
						HandledHosts["sm8"] = "stream.retr.example";
						HandledAt["sm8"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("sm8", smPkt, 0, 5000, false, 40014, 50000u, DateTime.UtcNow.Ticks);
						StreamServer("sm8", smPkt, 0, 5000, false, 40014, 50000u, DateTime.UtcNow.Ticks);
						StreamServer("sm8", smPkt, 0, 5000, false, 40014, 50000u, DateTime.UtcNow.Ticks);
						smRetrans = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 4;
						StreamServer("sm8", smPkt, 0, 3192, false, 40014, 55000u, DateTime.UtcNow.Ticks);
						smRetransOk = DiagStreamOk == smOk0 + 5 && StreamTrackedCount == 0;
					}
					// keep-alive: у второго ответа свой заголовок и своя длина (MINOR DeepSeek 29.12.2026)
					bool smKeep = false;
					bool smKeepOk = false;
					byte[] smHead300 = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 300\r\n\r\n");
					byte[] smHeadBig = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 100000\r\n\r\n");
					lock (Sync)
					{
						HandledHosts["sm9"] = "stream.keepalive.example";
						HandledAt["sm9"] = DateTime.UtcNow;
						uint smSeq = 60000u;
						Buffer.BlockCopy(smHead300, 0, smPkt, 0, smHead300.Length);
						StreamServer("sm9", smPkt, 0, smHead300.Length + 300, false, 40015, smSeq, DateTime.UtcNow.Ticks);
						smSeq += (uint)(smHead300.Length + 300);
						bool smKeepFirst = DiagStreamOk == smOk0 + 6 && StreamTrackedCount == 0;
						Buffer.BlockCopy(smHeadBig, 0, smPkt, 0, smHeadBig.Length);
						StreamServer("sm9", smPkt, 0, smHeadBig.Length + 400, false, 40015, smSeq, DateTime.UtcNow.Ticks);
						smSeq += (uint)(smHeadBig.Length + 400);
						smKeep = smKeepFirst && StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 6;
						smPkt[0] = 0x48;
						StreamServer("sm9", smPkt, 0, 100000 - 400, false, 40015, smSeq, DateTime.UtcNow.Ticks);
						smKeepOk = DiagStreamOk == smOk0 + 7 && StreamTrackedCount == 0;
					}
					// частично пришедшие данные (Bytes > 0) отказом приёма не считаются: клиент мог перестать читать
					// (буфер плеера), а повторы сегмента — быть потерей пакетов, не связанной с приёмом
					bool smPartial = false;
					bool smStall = false;
					bool smZeroOne = false;
					bool smZeroDiff = false;
					bool smSameSeqLen = false;
					bool smOneSeg = false;
					bool smNoRetrans = false;
					List<StreamStall> smZEv = null;
					SetHostTrick("stream.stall.example", 1, smNet);
					SetHostTrick("stream.zerostall.example", 1, smNet);
					SetHostTrick("stream.diffretr.example", 1, smNet);
					SetHostTrick("stream.seqlen.example", 1, smNet);
					lock (Sync)
					{
						HandledHosts["sm5"] = "stream.stall.example";
						HandledAt["sm5"] = DateTime.UtcNow;
						long smT0 = DateTime.UtcNow.Ticks;
						StreamServer("sm5", smPkt, 0, 100, false, 40005, 6000u, smT0);
						StreamClient("sm5", 44, 1000, smT0 + 5000000L);
						StreamClient("sm5", 44, 1000, smT0 + 9000000L);
						StreamClient("sm5", 44, 1000, smT0 + 14000000L);
						StreamClient("sm5", 44, 1000, smT0 + 20000000L);
						List<StreamStall> smLate = StreamTick(smT0 + 32000000L);
						smPartial = smLate == null || smLate.Count == 0;
						StreamTick(smT0 + 320000000L);
						// сервер не отдал ни байта прикладных данных (только рукопожатие 0x16), клиент повторил
						// один и тот же сегмент дважды → stall; один повтор или разные сегменты по разу — ещё нет
						HandledHosts["smZ"] = "stream.zerostall.example";
						HandledAt["smZ"] = DateTime.UtcNow;
						long smTZ = DateTime.UtcNow.Ticks;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x16;
						StreamServer("smZ", smPkt, 0, 500, false, 40006, 7000u, smTZ);
						StreamClient("smZ", 60, 1000, smTZ + 2000000L);
						StreamClient("smZ", 36, 1060, smTZ + 3000000L);
						StreamClient("smZ", 36, 1060, smTZ + 8000000L);
						List<StreamStall> smZEarly = StreamTick(smTZ + 32000000L);
						smZeroOne = smZEarly == null || smZEarly.Count == 0;
						StreamClient("smZ", 36, 1060, smTZ + 20000000L);
						smZEv = StreamTick(smTZ + 33000000L);
						smStall = smZEv != null && smZEv.Count == 1 && smZEv[0].Host == "stream.zerostall.example" && smZEv[0].Bytes == 0 && smZEv[0].ElapsedMs >= 3000 && smZEv[0].Trick == 1 && smZEv[0].Repeats == 2 && smZEv[0].Seq == 1060u;
						// разные сегменты, повторённые по одному разу, потоком вставшим не делают
						HandledHosts["smD"] = "stream.diffretr.example";
						HandledAt["smD"] = DateTime.UtcNow;
						long smTD = DateTime.UtcNow.Ticks;
						smPkt[0] = 0x16;
						StreamServer("smD", smPkt, 0, 500, false, 40007, 8000u, smTD);
						StreamClient("smD", 60, 1000, smTD + 1000000L);
						StreamClient("smD", 36, 1060, smTD + 2000000L);
						StreamClient("smD", 36, 1096, smTD + 3000000L);
						StreamClient("smD", 36, 1060, smTD + 8000000L);
						StreamClient("smD", 36, 1096, smTD + 9000000L);
						List<StreamStall> smDEv = StreamTick(smTD + 33000000L);
						smZeroDiff = smDEv == null || smDEv.Count == 0;
						StreamTick(smTD + 320000000L);
						// тот же seq, но другая длина (частичный ретрансмит) — не повтор одного сегмента
						HandledHosts["smSL"] = "stream.seqlen.example";
						HandledAt["smSL"] = DateTime.UtcNow;
						long smTS = DateTime.UtcNow.Ticks;
						smPkt[0] = 0x16;
						StreamServer("smSL", smPkt, 0, 500, false, 40008, 8500u, smTS);
						StreamClient("smSL", 60, 1000, smTS + 1000000L);
						StreamClient("smSL", 36, 1060, smTS + 2000000L);
						StreamClient("smSL", 20, 1060, smTS + 3000000L);
						StreamClient("smSL", 36, 1060, smTS + 8000000L);
						List<StreamStall> smSLEv = StreamTick(smTS + 33000000L);
						smSameSeqLen = smSLEv == null || smSLEv.Count == 0;
						StreamTick(smTS + 320000000L);
						HandledHosts["sm6"] = "stream.oneseg.example";
						HandledAt["sm6"] = DateTime.UtcNow;
						long smT1 = DateTime.UtcNow.Ticks;
						StreamServer("sm6", smPkt, 0, 100, false, 40006, 7000u, smT1);
						StreamClient("sm6", 44, 1000, smT1 + 5000000L);
						List<StreamStall> smOne = StreamTick(smT1 + 40000000L);
						smOneSeg = smOne == null || smOne.Count == 0;
						// доводим поток до истечения TTL (30 с), чтобы в статистике не осталось незакрытых
						StreamTick(smT1 + 320000000L);
						// upload/keep-alive: два новых сегмента клиента — не ретрансмиссии, stall не ставим
						HandledHosts["sm6b"] = "stream.noretrans.example";
						HandledAt["sm6b"] = DateTime.UtcNow;
						long smT1b = DateTime.UtcNow.Ticks;
						StreamServer("sm6b", smPkt, 0, 500, false, 40009, 8000u, smT1b);
						StreamClient("sm6b", 60, 1000, smT1b + 5000000L);
						StreamClient("sm6b", 60, 1060, smT1b + 9000000L);
						StreamClient("sm6b", 60, 1120, smT1b + 12000000L);
						List<StreamStall> smNoRetr = StreamTick(smT1b + 40000000L);
						smNoRetrans = smNoRetr == null || smNoRetr.Count == 0;
						StreamTick(smT1b + 320000000L);
					}
					bool smStallCount = DiagStreamStalled == smStall0 + 1;
					// TLS: рукопожатие (0x16) не в счёт, пока клиент не ответил; данные сервера после Finished считаются
					bool smTls = false;
					bool smTlsStall = false;
					lock (Sync)
					{
						HandledHosts["smT"] = "stream.tls.example";
						Array.Clear(smPkt, 0, 2048);
						HandledAt["smT"] = DateTime.UtcNow;
						long smTT = DateTime.UtcNow.Ticks;
						smPkt[0] = 0x16;
						StreamServer("smT", smPkt, 0, 5000, false, 40010, 9000u, smTT);
						bool tlsNoHandshake = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 7;
						StreamClient("smT", 60, 1000, smTT + 5000000L);
						smPkt[0] = 0x17;
						StreamServer("smT", smPkt, 0, 500, false, 40010, 14000u, smTT + 6000000L);
						bool tlsAppData = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 7;
						StreamServer("smT", smPkt, 0, StreamOkBytes - 500, false, 40010, 14500u, smTT + 7000000L);
						smTls = tlsNoHandshake && tlsAppData && DiagStreamOk == smOk0 + 8 && StreamTrackedCount == 0;
						SetHostTrick("stream.tlsstall.example", 3, smNet);
						HandledHosts["smT2"] = "stream.tlsstall.example";
						HandledAt["smT2"] = DateTime.UtcNow;
						long smTT2 = DateTime.UtcNow.Ticks;
						smPkt[0] = 0x16;
						StreamServer("smT2", smPkt, 0, 500, false, 40011, 20000u, smTT2);
						StreamClient("smT2", 60, 1000, smTT2 + 2000000L);
						smPkt[0] = 0x17;
						StreamServer("smT2", smPkt, 0, 1533, false, 40011, 20500u, smTT2 + 3000000L);
						StreamClient("smT2", 36, 1060, smTT2 + 4000000L);
						StreamClient("smT2", 36, 1060, smTT2 + 9000000L);
						StreamClient("smT2", 36, 1060, smTT2 + 14000000L);
						List<StreamStall> smTlsEv = StreamTick(smTT2 + 33000000L);
						// 1533 байта прикладных данных уже пришли — это не отказ приёма (буфер/пауза клиента)
						smTlsStall = smTlsEv == null || smTlsEv.Count == 0;
						StreamTick(smTT2 + 320000000L);
					}
					// TLS-признак живёт на соединении: после истечения потока (рукопожатие не закончено)
					// следующие 0x17 снова не считаются до ответа клиента (MINOR DeepSeek 29.12.2026)
					bool smTlsAfter = false;
					lock (Sync)
					{
						HandledHosts["smT3"] = "stream.tlsafter.example";
						HandledAt["smT3"] = DateTime.UtcNow;
						long smTT3 = DateTime.UtcNow.Ticks;
						smPkt[0] = 0x16;
						StreamServer("smT3", smPkt, 0, 5000, false, 40016, 70000u, smTT3);
						StreamTick(smTT3 + 310000000L);
						bool smT3Expired = StreamTrackedCount == 0;
						smPkt[0] = 0x17;
						StreamServer("smT3", smPkt, 0, StreamOkBytes, false, 40016, 75000u, smTT3 + 320000000L);
						bool smT3Hidden = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 8;
						StreamClient("smT3", 60, 1000, smTT3 + 330000000L);
						StreamServer("smT3", smPkt, 0, StreamOkBytes, false, 40016, 75000u + StreamOkBytes, smTT3 + 340000000L);
						smTlsAfter = smT3Expired && smT3Hidden && DiagStreamOk == smOk0 + 9 && StreamTrackedCount == 0;
					}
					// out-of-order: сегмент, пришедший раньше уже учтённого, добавляет свою непокрытую часть,
					// перекрытие — нет (MINOR DeepSeek 29.12.2026)
					bool smOoo = false;
					bool smOverlap = false;
					lock (Sync)
					{
						HandledHosts["smO"] = "stream.ooo.example";
						HandledAt["smO"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						// реальный out-of-order: сначала приходит поздний сегмент, затем ранний
						StreamServer("smO", smPkt, 0, 3000, false, 40020, 55000u, DateTime.UtcNow.Ticks);
						StreamServer("smO", smPkt, 0, 5000, false, 40020, 50000u, DateTime.UtcNow.Ticks);
						bool smOooTracked = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 9;
						StreamServer("smO", smPkt, 0, 200, false, 40020, 58000u, DateTime.UtcNow.Ticks);
						smOoo = smOooTracked && DiagStreamOk == smOk0 + 10 && StreamTrackedCount == 0;
						HandledHosts["smV"] = "stream.overlap.example";
						HandledAt["smV"] = DateTime.UtcNow;
						StreamServer("smV", smPkt, 0, 3000, false, 40021, 60000u, DateTime.UtcNow.Ticks);
						StreamServer("smV", smPkt, 0, 2000, false, 40021, 60500u, DateTime.UtcNow.Ticks);
						smOverlap = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 10;
						StreamTick(DateTime.UtcNow.Ticks + 320000000L);
					}
					// ретрансмиссия первого сегмента заголовка не дублирует байты: Content-Length разбирается,
					// короткий ответ подтверждается по телу, а не ложным FIN-порогом (MINOR DeepSeek 29.12.2026)
					bool smHdr = false;
					byte[] smPad = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nX-Pad: " + new string('x', 1200) + "\r\nContent-Length: 5000\r\n\r\n");
					lock (Sync)
					{
						HandledHosts["smH"] = "stream.hdrretr.example";
						HandledAt["smH"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						Buffer.BlockCopy(smPad, 0, smPkt, 0, 1000);
						StreamServer("smH", smPkt, 0, 1000, false, 40022, 70000u, DateTime.UtcNow.Ticks);
						StreamServer("smH", smPkt, 0, 1000, false, 40022, 70000u, DateTime.UtcNow.Ticks);
						Buffer.BlockCopy(smPad, 1000, smPkt, 0, smPad.Length - 1000);
						StreamServer("smH", smPkt, 0, smPad.Length - 1000, false, 40022, 71000u, DateTime.UtcNow.Ticks);
						bool smHdrWait = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 10;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("smH", smPkt, 0, 5000, false, 40022, 71000u + (uint)(smPad.Length - 1000), DateTime.UtcNow.Ticks);
						smHdr = smHdrWait && DiagStreamOk == smOk0 + 11 && StreamTrackedCount == 0;
					}
					// заголовок по seq: вторая часть пришла раньше первой — после закрытия пропуска Content-Length
					// разбирается, короткое тело подтверждает поток (MINOR Kimi и DeepSeek 29.12.2026)
					bool smHdr2 = false;
					byte[] smHead2 = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 500\r\n\r\n");
					int smSplit = 20;
					lock (Sync)
					{
						HandledHosts["smH2"] = "stream.hdrord.example";
						HandledAt["smH2"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						Buffer.BlockCopy(smHead2, smSplit, smPkt, 0, smHead2.Length - smSplit);
						StreamServer("smH2", smPkt, 0, smHead2.Length - smSplit, false, 40023, 80000u + (uint)smSplit, DateTime.UtcNow.Ticks);
						bool smHdr2Tail = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 11;
						Buffer.BlockCopy(smHead2, 0, smPkt, 0, smSplit);
						StreamServer("smH2", smPkt, 0, smSplit, false, 40023, 80000u, DateTime.UtcNow.Ticks);
						bool smHdr2Joined = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 11;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("smH2", smPkt, 0, 500, false, 40023, 80000u + (uint)smHead2.Length, DateTime.UtcNow.Ticks);
						smHdr2 = smHdr2Tail && smHdr2Joined && StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 12;
					}
					// переиспользованный 4-tuple: новое TLS-соединение не наследует Tls=false от прежнего HTTP-потока
					// (MINOR DeepSeek 29.12.2026)
					bool smReuse = false;
					lock (Sync)
					{
						HandledHosts["smR4"] = "stream.reuse.example";
						HandledAt["smR4"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("smR4", smPkt, 0, 100, false, 40024, 100000u, DateTime.UtcNow.Ticks);
						StreamServer("smR4", smPkt, 0, StreamOkBytes, false, 40024, 100100u, DateTime.UtcNow.Ticks);
						bool smReuseFirst = DiagStreamOk == smOk0 + 13 && StreamTrackedCount == 0;
						smPkt[0] = 0x16;
						StreamServer("smR4", smPkt, 0, StreamOkBytes, false, 40024, 200000u, DateTime.UtcNow.Ticks);
						bool smReuseTls = smReuseFirst && StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 13;
						StreamClient("smR4", 60, 1000, DateTime.UtcNow.Ticks);
						smPkt[0] = 0x17;
						StreamServer("smR4", smPkt, 0, 200, false, 40024, 208192u, DateTime.UtcNow.Ticks);
						bool smReuseTracked = smReuseTls && StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 13;
						StreamTick(DateTime.UtcNow.Ticks + 320000000L);
						// TLS → открытый текст на том же 4-tuple: признак TLS сбрасывается, поток снова считается
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("smR4", smPkt, 0, 100, false, 40024, 300000u, DateTime.UtcNow.Ticks);
						StreamServer("smR4", smPkt, 0, StreamOkBytes, false, 40024, 300100u, DateTime.UtcNow.Ticks);
						smReuse = smReuseTracked && StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 14;
					}
					// post-handshake запись 0x16 на установленном TLS-соединении не сбрасывает готовность
					// (MINOR DeepSeek 29.12.2026)
					bool smPostHs = false;
					lock (Sync)
					{
						HandledHosts["smPH"] = "stream.posths.example";
						HandledAt["smPH"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x16;
						StreamServer("smPH", smPkt, 0, 500, false, 40026, 90000u, DateTime.UtcNow.Ticks);
						StreamClient("smPH", 60, 1000, DateTime.UtcNow.Ticks);
						smPkt[0] = 0x17;
						StreamServer("smPH", smPkt, 0, StreamOkBytes, false, 40026, 90500u, DateTime.UtcNow.Ticks);
						bool smPostHsFirst = StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 15;
						smPkt[0] = 0x16;
						smPkt[5] = 4;
						StreamServer("smPH", smPkt, 0, 100, false, 40026, 100000u, DateTime.UtcNow.Ticks);
						bool smPostHsNew = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 15;
						smPkt[0] = 0x17;
						StreamServer("smPH", smPkt, 0, StreamOkBytes, false, 40026, 100100u, DateTime.UtcNow.Ticks);
						smPostHs = smPostHsFirst && smPostHsNew && StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 16;
					}
					// переполнение 32-битного seq: диапазоны через границу не теряются, ретрансмиссия не считается
					// новыми байтами (NIT DeepSeek 29.12.2026)
					bool smWrap = false;
					lock (Sync)
					{
						HandledHosts["smW"] = "stream.wrap.example";
						HandledAt["smW"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("smW", smPkt, 0, 5000, false, 40025, 0xFFFFFF00u, DateTime.UtcNow.Ticks);
						StreamServer("smW", smPkt, 0, 3000, false, 40025, 0x1288u, DateTime.UtcNow.Ticks);
						bool smWrap8k = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 16;
						StreamServer("smW", smPkt, 0, 5000, false, 40025, 0xFFFFFF00u, DateTime.UtcNow.Ticks);
						bool smWrapRetr = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 16;
						StreamServer("smW", smPkt, 0, 200, false, 40025, 0x1E40u, DateTime.UtcNow.Ticks);
						smWrap = smWrap8k && smWrapRetr && DiagStreamOk == smOk0 + 17 && StreamTrackedCount == 0;
					}
					// заголовок с пропуском между началом и хвостом: хвост, начало, середина — собирается по seq
					// (MINOR DeepSeek 29.12.2026)
					bool smHdr3 = false;
					lock (Sync)
					{
						HandledHosts["smH3"] = "stream.hdrgap.example";
						HandledAt["smH3"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						Buffer.BlockCopy(smHead2, 20, smPkt, 0, 20);
						StreamServer("smH3", smPkt, 0, 20, false, 40027, 120020u, DateTime.UtcNow.Ticks);
						Buffer.BlockCopy(smHead2, 0, smPkt, 0, 10);
						StreamServer("smH3", smPkt, 0, 10, false, 40027, 120000u, DateTime.UtcNow.Ticks);
						bool smHdr3Gap = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 17;
						Buffer.BlockCopy(smHead2, 10, smPkt, 0, 10);
						StreamServer("smH3", smPkt, 0, 10, false, 40027, 120010u, DateTime.UtcNow.Ticks);
						bool smHdr3Joined = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 17;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("smH3", smPkt, 0, 500, false, 40027, 120000u + (uint)smHead2.Length, DateTime.UtcNow.Ticks);
						smHdr3 = smHdr3Gap && smHdr3Joined && StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 18;
					}
					// тело пришло раньше начала заголовка: начало и середина дозаписываются слева по seq
					bool smHdr4 = false;
					lock (Sync)
					{
						HandledHosts["smH4"] = "stream.bodyfirst.example";
						HandledAt["smH4"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x48;
						StreamServer("smH4", smPkt, 0, 500, false, 40028, 140040u, DateTime.UtcNow.Ticks);
						bool smHdr4Body = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 18;
						Buffer.BlockCopy(smHead2, 20, smPkt, 0, 20);
						StreamServer("smH4", smPkt, 0, 20, false, 40028, 140020u, DateTime.UtcNow.Ticks);
						Buffer.BlockCopy(smHead2, 0, smPkt, 0, 10);
						StreamServer("smH4", smPkt, 0, 10, false, 40028, 140000u, DateTime.UtcNow.Ticks);
						bool smHdr4Gap = StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 18;
						Buffer.BlockCopy(smHead2, 10, smPkt, 0, 10);
						StreamServer("smH4", smPkt, 0, 10, false, 40028, 140010u, DateTime.UtcNow.Ticks);
						smHdr4 = smHdr4Body && smHdr4Gap && StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 19;
					}
					// новое TLS-рукопожатие на переиспользованном 4-tuple после прежнего TLS без FIN:
					// ServerHello не считается данными, пока клиент снова не ответит (MINOR DeepSeek 29.12.2026)
					bool smTlsReuse = false;
					lock (Sync)
					{
						HandledHosts["smTR"] = "stream.tlsreuse.example";
						HandledAt["smTR"] = DateTime.UtcNow;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x16;
						smPkt[5] = 2;
						StreamServer("smTR", smPkt, 0, 500, false, 40029, 200000u, DateTime.UtcNow.Ticks);
						StreamClient("smTR", 60, 1000, DateTime.UtcNow.Ticks);
						smPkt[0] = 0x17;
						StreamServer("smTR", smPkt, 0, StreamOkBytes, false, 40029, 200500u, DateTime.UtcNow.Ticks);
						bool smTlsReuseFirst = StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 20;
						Array.Clear(smPkt, 0, 2048);
						smPkt[0] = 0x16;
						smPkt[5] = 2;
						StreamServer("smTR", smPkt, 0, StreamOkBytes, false, 40029, 400000u, DateTime.UtcNow.Ticks);
						bool smTlsReuseHs = smTlsReuseFirst && StreamTrackedCount == 1 && DiagStreamOk == smOk0 + 20;
						StreamClient("smTR", 60, 2000, DateTime.UtcNow.Ticks);
						smPkt[0] = 0x17;
						StreamServer("smTR", smPkt, 0, StreamOkBytes, false, 40029, 408192u, DateTime.UtcNow.Ticks);
						smTlsReuse = smTlsReuseHs && StreamTrackedCount == 0 && DiagStreamOk == smOk0 + 21;
					}
					// событие «поток встал» переключает приём 1 (fake) → 3 (fake+multisplit+seqovl)
					if (smZEv != null && smZEv.Count > 0) StreamApplyStall(smZEv[0]);
					int smAfter = GetHostTrick("stream.zerostall.example");
					bool smFailover = smAfter == 3;
					// второй поток того же хоста в окне дедупликации приём не двигает (3 → 4 не происходит)
					StreamApplyStall(new StreamStall { Host = "stream.zerostall.example", Trick = 3, Bytes = 0, ElapsedMs = 3300 });
					bool smDedupe = GetHostTrick("stream.zerostall.example") == 3;
					// событие от потока, шедшего под другим приёмом, отказ не пишет, приём не двигает и окно дедупликации не занимает
					SetHostTrick("stream.mismatch.example", 3, smNet);
					StreamApplyStall(new StreamStall { Host = "stream.mismatch.example", Trick = 1, Bytes = 60, ElapsedMs = 4000 });
					bool smMismatch = GetHostTrick("stream.mismatch.example") == 3 && !StrategyState.FailChain.ContainsKey("stream.mismatch.example");
					StreamApplyStall(new StreamStall { Host = "stream.mismatch.example", Trick = 3, Bytes = 60, ElapsedMs = 4000 });
					bool smMismatchThen = GetHostTrick("stream.mismatch.example") == 4;
					// гонка: приём сменили между событием stall и его применением — событие от прежнего приёма
					// ничего не двигает (MINOR Kimi 29.12.2026), а следующее событие уже нового приёма обрабатывается
					ResetWaveForTest();
					SetHostTrick("stream.raced.example", 3, smNet);
					StreamStall smStale = new StreamStall();
					smStale.Host = "stream.raced.example";
					smStale.Trick = 3;
					smStale.Bytes = 60;
					smStale.ElapsedMs = 4000;
					SetHostTrick("stream.raced.example", 4, smNet);
					StreamApplyStall(smStale);
					bool smStaleOk = GetHostTrick("stream.raced.example") == 4 && !StrategyState.FailChain.ContainsKey("stream.raced.example");
					StreamApplyStall(new StreamStall { Host = "stream.raced.example", Trick = 4, Bytes = 60, ElapsedMs = 4000 });
					bool smStaleThen = GetHostTrick("stream.raced.example") == 5;
					// Failover не обработал событие (сеть не определена) — отметка «stall обработан» снимается,
					// следующее настоящее событие не подавляется (NIT DeepSeek 29.12.2026)
					bool smRelease = false;
					SetHostTrick("stream.release.example", 0, smNet);
					SetNetForTest("");
					StreamApplyStall(new StreamStall { Host = "stream.release.example", Trick = 0, Bytes = 60, ElapsedMs = 4000 });
					bool smReleaseSame = GetHostTrick("stream.release.example") == 0;
					SetNetForTest(smNet);
					StreamApplyStall(new StreamStall { Host = "stream.release.example", Trick = 0, Bytes = 60, ElapsedMs = 4000 });
					smRelease = smReleaseSame && GetHostTrick("stream.release.example") != 0;
					// голосовые медиа-хосты не трогаем
					int smVoiceBefore = TrickOrDefault("finland14094.discord.media");
					StreamApplyStall(new StreamStall { Host = "finland14094.discord.media", Trick = smVoiceBefore, Bytes = 50, ElapsedMs = 5000 });
					bool smVoice = TrickOrDefault("finland14094.discord.media") == smVoiceBefore;
					// 2.31.19: поток самого релея приём не двигает — релей сам просит смену после исчерпания адресов
					ResetWaveForTest();
					SetHostTrick("stream.relay.example", 3, smNet);
					StreamApplyStall(new StreamStall { Host = "stream.relay.example", Trick = 3, Bytes = 0, ElapsedMs = 4000, Relay = true });
					bool smRelayQuiet = GetHostTrick("stream.relay.example") == 3 && !StrategyState.FailChain.ContainsKey("stream.relay.example");
					// «без обхода» не трогаем
					SetHostTrick("stream.off.example", 2, smNet);
					StreamApplyStall(new StreamStall { Host = "stream.off.example", Trick = 2, Bytes = 50, ElapsedMs = 5000 });
					bool smOff = GetHostTrick("stream.off.example") == 2;
					// своя стратегия: на своём хосте — отказ в сети (NoteFailed), на чужом — только отметка хоста
					CustomStrategy smOwn = new CustomStrategy();
					smOwn.Cuts = "mid";
					smOwn.Fakes = 3;
					smOwn.Fool = 3;
					int smOwnId = CustomStrategies.Register(smOwn);
					bool smOwnSet = smOwnId >= 100 && CustomStrategies.SetResult(smOwnId, "stream.own.example", true);
					bool smOwnHost = smOwnSet && SetHostTrick("stream.own.example", smOwnId, smNet);
					StreamApplyStall(new StreamStall { Host = "stream.own.example", Trick = smOwnId, Bytes = 60, ElapsedMs = 4000 });
					bool smOwnFailed = smOwnSet && CustomStrategies.IsFailed(smOwn.Signature) && GetHostTrick("stream.own.example") != smOwnId;
					CustomStrategy smOwn2 = new CustomStrategy();
					smOwn2.Cuts = "mid+4";
					smOwn2.Fakes = 3;
					smOwn2.Fool = 3;
					int smOwn2Id = CustomStrategies.Register(smOwn2);
					bool smOwn2Set = smOwn2Id >= 100 && CustomStrategies.SetResult(smOwn2Id, "stream.owner2.example", true);
					bool smForeignHost = smOwn2Set && SetHostTrick("stream.foreign.example", smOwn2Id, smNet);
					StreamApplyStall(new StreamStall { Host = "stream.foreign.example", Trick = smOwn2Id, Bytes = 60, ElapsedMs = 4000 });
					CustomStrategy smOwn2Stored = smOwn2Set ? CustomStrategies.Get(smOwn2Id) : null;
					bool smForeign = smOwn2Stored != null && CustomStrategies.IsHostFailed(smOwn2Stored, "stream.foreign.example") && !CustomStrategies.IsFailed(smOwn2.Signature);
					// своя стратегия, но приём уже сменился до применения stall: отказ не пишется ни в сеть, ни на хост
					CustomStrategy smOwn3 = new CustomStrategy();
					smOwn3.Cuts = "mid";
					smOwn3.Fakes = 4;
					smOwn3.Fool = 3;
					int smOwn3Id = CustomStrategies.Register(smOwn3);
					bool smOwn3Set = smOwn3Id >= 100 && CustomStrategies.SetResult(smOwn3Id, "stream.own3.example", true) && SetHostTrick("stream.own3.example", smOwn3Id, smNet);
					SetHostTrick("stream.own3.example", 3, smNet);
					StreamApplyStall(new StreamStall { Host = "stream.own3.example", Trick = smOwn3Id, Bytes = 60, ElapsedMs = 4000 });
					CustomStrategy smOwn3Stored = smOwn3Set ? CustomStrategies.Get(smOwn3Id) : null;
					bool smOwnStale = smOwn3Set && smOwn3Stored != null && !CustomStrategies.IsFailed(smOwn3.Signature) && !CustomStrategies.IsHostFailed(smOwn3Stored, "stream.own3.example");
					// успех другого потока того же хоста защищает от устаревшего stall-события
					SetHostTrick("stream.race.example", 3, smNet);
					lock (Sync)
					{
						HandledHosts["smR"] = "stream.race.example";
						HandledAt["smR"] = DateTime.UtcNow;
						smPkt[0] = 0x48;
						StreamServer("smR", smPkt, 0, StreamOkBytes, false, 40012, 30000u, DateTime.UtcNow.Ticks);
					}
					StreamApplyStall(new StreamStall { Host = "stream.race.example", Trick = 3, Bytes = 100, ElapsedMs = 3300 });
					bool smRecentOk = GetHostTrick("stream.race.example") == 3 && !StrategyState.FailChain.ContainsKey("stream.race.example");
					// выключатель StreamConfirmOn=false на ходу сбрасывает накопленные потоки и не судит их
					bool smConfirmOff = false;
					lock (Sync)
					{
						HandledHosts["smD"] = "stream.offswitch.example";
						HandledAt["smD"] = DateTime.UtcNow;
						StreamServer("smD", smPkt, 0, 100, false, 40013, 40000u, DateTime.UtcNow.Ticks);
					}
					bool smOffTracked = StreamTrackedCount == 1;
					StreamConfirmOn = false;
					lock (Sync)
					{
						List<StreamStall> smOffEv = StreamTick(DateTime.UtcNow.Ticks + 50000000L);
						smConfirmOff = smOffTracked && (smOffEv == null || smOffEv.Count == 0) && StreamTrackedCount == 0;
					}
					StreamConfirmOn = true;
					// фоновая проба (BeginProbe…EndProbe) и её порт в окне исключения не создают поток и не двигают приём
					BeginProbe("stream.probe.example", 100, 40201);
					lock (Sync)
					{
						HandledHosts["smP"] = "stream.probe.example";
						HandledAt["smP"] = DateTime.UtcNow;
						StreamServer("smP", smPkt, 0, 100, false, 40201, 50000u, DateTime.UtcNow.Ticks);
						StreamServer("smP", smPkt, 0, StreamOkBytes, false, 40201, 50100u, DateTime.UtcNow.Ticks);
					}
					EndProbe();
					bool smProbe = StreamTrackedCount == 0;
					lock (Sync)
					{
						StreamServer("smP", smPkt, 0, 100, false, 40201, 60000u, DateTime.UtcNow.Ticks);
					}
					bool smProbeEx = StreamTrackedCount == 0;
					// калибровка (пробные потоки автоподбора) в статистику потока не идёт
					Calibrating = true;
					lock (Sync)
					{
						HandledHosts["smC"] = "stream.calib.example";
						HandledAt["smC"] = DateTime.UtcNow;
						StreamServer("smC", smPkt, 0, 100, false, 40301, 70000u, DateTime.UtcNow.Ticks);
					}
					Calibrating = false;
					bool smCalib = StreamTrackedCount == 0;
					// подтверждённый поток снимает цепочку отказов хоста
					CommitLearnForTest("stream.ok.example", 3, smNet);
					lock (StrategyState.Gate)
					{
						StrategyState.FailChainState smChain = new StrategyState.FailChainState();
						smChain.Net = smNet;
						StrategyState.FailChain["stream.ok.example"] = smChain;
					}
					bool smChainBefore = StrategyState.FailChain.ContainsKey("stream.ok.example");
					lock (Sync)
					{
						HandledHosts["sm7"] = "stream.ok.example";
						HandledAt["sm7"] = DateTime.UtcNow;
						StreamServer("sm7", smPkt, 0, StreamOkBytes, false, 40007, 90000u, DateTime.UtcNow.Ticks);
					}
					bool smChainCleared = !StrategyState.FailChain.ContainsKey("stream.ok.example");
					// seq для StreamClient берётся из TCP-заголовка, а не из payload (баг 2.31.6: читался payload[4..7])
					bool smTcpSeq = false;
					lock (Sync)
					{
						StreamReset();
						HandledHosts.Clear();
						HandledAt.Clear();
						byte[] tpPkt = new byte[20 + 20 + 140];
						tpPkt[0] = 0x45;
						tpPkt[2] = (byte)(tpPkt.Length >> 8);
						tpPkt[3] = (byte)(tpPkt.Length & 0xFF);
						tpPkt[8] = 64;
						tpPkt[9] = 6;
						tpPkt[12] = 10;
						tpPkt[16] = 10;
						tpPkt[19] = 3;
						tpPkt[20] = 0xC0;
						tpPkt[22] = 0x01;
						tpPkt[23] = 0xBB;
						tpPkt[24] = 0x12;
						tpPkt[25] = 0x34;
						tpPkt[26] = 0x56;
						tpPkt[27] = 0x78;
						tpPkt[32] = 0x50;
						tpPkt[40] = 0x99;
						tpPkt[44] = 0x01;
						tpPkt[45] = 0x01;
						tpPkt[46] = 0x17;
						tpPkt[47] = 0x03;
						string tpKey = FlowKey(tpPkt, 20);
						HandledHosts[tpKey] = "stream.seq.example";
						HandledAt[tpKey] = DateTime.UtcNow;
						StreamServer(tpKey, tpPkt, 40, 100, false, 40021, 1000u, DateTime.UtcNow.Ticks);
						TryPayload(tpPkt, (uint)tpPkt.Length, new byte[80], 20, 20);
						TryPayload(tpPkt, (uint)tpPkt.Length, new byte[80], 20, 20);
						StreamFlow tpFlow;
						smTcpSeq = StreamFlows.TryGetValue(tpKey, out tpFlow) && tpFlow.MaxRepeat == 1 && tpFlow.RepeatSeq == 0x12345678u;
					}
					// этап 4 (2.31.8): ACK-детектор — сервер не подтверждает данные клиента дольше порога
					bool smAckStall = false;
					bool smAckOnce = false;
					bool smAckNo = false;
					bool smAckPart = false;
					bool smAckTtfb = false;
					bool smAckVoice = false;
					bool smAckOff = false;
					bool smAckHandled = false;
					bool smAckUnavail = false;
					bool smAckRetr = false;
					bool smAckPend = false;
					bool smAckPendStale = false;
					bool smAckTtfbNet = false;
					bool smAckData = false;
					bool smAckTrick = false;
					bool smAckOld = false;
					bool smAckStaleAck = false;
					bool smAckProbe = false;
					bool smAckClean = false;
					bool smAckHttp = false;
					bool smAckTryHttp = false;
					AckStall smAckEv = null;
					AckStall smAckTrickEv = null;
					ResetWaveForTest();
					SetHostTrick("stream.ack.example", 1, smNet);
					lock (Sync)
					{
						StreamReset();
						HandledHosts.Clear();
						HandledAt.Clear();
						HandledTrick.Clear();
						AckWatchOn = true;
						AckWatchAvailable = true;
						long at0 = DateTime.UtcNow.Ticks;
						DateTime atNow = new DateTime(at0);
						// 1) 100 Б отправлено, сервер молчит: до 2 с (порог по умолчанию) события нет, после — есть
						HandledHosts["smA"] = "stream.ack.example";
						HandledAt["smA"] = atNow;
						AckWatchClient("smA", 100, 1000u, 40031, at0);
						bool ackEarly = AckWatchTick(at0 + 15000000L) == null;
						List<AckStall> ackList = AckWatchTick(at0 + 21000000L);
						if (ackList != null && ackList.Count == 1)
						{
							smAckEv = ackList[0];
						}
						smAckStall = ackEarly && smAckEv != null && smAckEv.Host == "stream.ack.example" && smAckEv.Trick == 1 && smAckEv.UnackedBytes == 100 && smAckEv.UnackedMs >= 2000;
						// одно событие на эпизод: без новых данных повторного нет
						smAckOnce = AckWatchTick(at0 + 30000000L) == null;
						// 2) сервер подтвердил всё — события нет
						HandledHosts["smB"] = "stream.ackb.example";
						HandledAt["smB"] = atNow;
						AckWatchClient("smB", 100, 1000u, 40032, at0);
						AckWatchServerAck("smB", 1100u, at0 + 500000L);
						smAckNo = AckWatchTick(at0 + 50000000L) == null;
						// 3) подтверждена часть: остаток ждёт порог от момента последнего ACK
						HandledHosts["smC"] = "stream.ackc.example";
						HandledAt["smC"] = atNow;
						AckWatchClient("smC", 100, 1000u, 40033, at0);
						AckWatchServerAck("smC", 1050u, at0 + 500000L);
						bool ackPartEarly = AckWatchTick(at0 + 10000000L) == null;
						List<AckStall> ackPart = AckWatchTick(at0 + 22000000L);
						smAckPart = ackPartEarly && ackPart != null && ackPart.Count == 1 && ackPart[0].Host == "stream.ackc.example" && ackPart[0].UnackedBytes == 50 && ackPart[0].MaxAck == 1050u;
						// 4) порог адаптивный: TTFB 1000 мс → 3000 мс
						AckWatchNoteTtfb("stream.ackttfb.example", 1000.0);
						HandledHosts["smD"] = "stream.ackttfb.example";
						HandledAt["smD"] = atNow;
						AckWatchClient("smD", 100, 1000u, 40034, at0);
						bool ackTtfbEarly = AckWatchTick(at0 + 25000000L) == null;
						List<AckStall> ackTtfb = AckWatchTick(at0 + 32000000L);
						smAckTtfb = ackTtfbEarly && ackTtfb != null && ackTtfb.Count == 1 && ackTtfb[0].UnackedMs >= 3000;
						// 5) голос не наблюдается
						HandledHosts["smV"] = "finland14094.discord.media";
						HandledAt["smV"] = atNow;
						AckWatchClient("smV", 100, 1000u, 40035, at0);
						smAckVoice = AckWatchTick(at0 + 50000000L) == null;
						// 6) выключатель на ходу: события нет, накопленное сброшено (после включения его уже нет)
						HandledHosts["smE"] = "stream.acke.example";
						HandledAt["smE"] = atNow;
						AckWatchClient("smE", 100, 1000u, 40036, at0);
						AckWatchOn = false;
						bool ackOffTick = AckWatchTick(at0 + 25000000L) == null;
						AckWatchOn = true;
						smAckOff = ackOffTick && AckWatchTick(at0 + 25000000L) == null;
						// 7) новый обработанный запрос/соединение (MarkDone) закрывает прежний учёт
						HandledHosts["smF"] = "stream.ackf.example";
						HandledAt["smF"] = atNow;
						AckWatchClient("smF", 100, 1000u, 40037, at0);
						AckWatchOnHandled("smF");
						bool ackHandled = AckWatchTick(at0 + 25000000L) == null;
						// 8) сброс движка (StreamReset) чистит и учёт ACK
						HandledHosts["smG"] = "stream.ackg.example";
						HandledAt["smG"] = atNow;
						AckWatchClient("smG", 100, 1000u, 40038, at0);
						StreamReset();
						smAckHandled = ackHandled && AckWatchTick(at0 + 25000000L) == null;
						// 10) наблюдатель ACK недоступен: данные не учитываются, события нет
						AckWatchAvailable = false;
						HandledHosts["smU"] = "stream.acku.example";
						HandledAt["smU"] = atNow;
						AckWatchClient("smU", 100, 1000u, 40039, at0);
						bool ackUnavailTick = AckWatchTick(at0 + 25000000L) == null;
						AckWatchAvailable = true;
						smAckUnavail = ackUnavailTick && AckWatchTick(at0 + 25000000L) == null;
						// 11) ретрансмит того же сегмента после события его не повторяет; новые данные — новый эпизод
						HandledHosts["smR2"] = "stream.ackretr.example";
						HandledAt["smR2"] = atNow;
						AckWatchClient("smR2", 100, 1000u, 40040, at0);
						bool ackRetrFirst = AckWatchTick(at0 + 21000000L) != null;
						AckWatchClient("smR2", 100, 1000u, 40040, at0 + 30000000L);
						bool ackRetrRepeat = AckWatchTick(at0 + 55000000L) == null;
						AckWatchClient("smR2", 50, 1100u, 40040, at0 + 60000000L);
						List<AckStall> ackRetrNew = AckWatchTick(at0 + 83000000L);
						smAckRetr = ackRetrFirst && ackRetrRepeat && ackRetrNew != null && ackRetrNew.Count == 1 && ackRetrNew[0].Host == "stream.ackretr.example" && ackRetrNew[0].UnackedBytes == 150;
						// 12) ACK раньше первого клиентского сегмента: полный — события нет; частичный — остаток ждёт порог; старый (до seq) — не в счёт
						HandledHosts["smP2"] = "stream.ackpend.example";
						HandledAt["smP2"] = atNow;
						AckWatchServerAck("smP2", 1100u, at0 + 1000000L);
						AckWatchClient("smP2", 100, 1000u, 40041, at0 + 1500000L);
						bool ackPendFull = AckWatchTick(at0 + 50000000L) == null;
						HandledHosts["smP3"] = "stream.ackpendpart.example";
						HandledAt["smP3"] = atNow;
						AckWatchServerAck("smP3", 1050u, at0 + 1000000L);
						AckWatchClient("smP3", 100, 1000u, 40042, at0 + 1500000L);
						bool ackPendPartEarly = AckWatchTick(at0 + 15000000L) == null;
						List<AckStall> ackPendPart = AckWatchTick(at0 + 23000000L);
						smAckPend = ackPendFull && ackPendPartEarly && ackPendPart != null && ackPendPart.Count == 1 && ackPendPart[0].UnackedBytes == 50 && ackPendPart[0].MaxAck == 1050u;
						HandledHosts["smP4"] = "stream.ackpendold.example";
						HandledAt["smP4"] = atNow;
						AckWatchServerAck("smP4", 900u, at0 + 1000000L);
						AckWatchClient("smP4", 100, 1000u, 40043, at0 + 1500000L);
						List<AckStall> ackPendOld = AckWatchTick(at0 + 23000000L);
						smAckPendStale = ackPendOld != null && ackPendOld.Count == 1 && ackPendOld[0].UnackedBytes == 100;
						// 13) TTFB учится по сети: в другой сети старый быстрый замер не снижает порог
						AckWatchNoteTtfb("stream.acknet.example", 1000.0);
						HandledHosts["smN"] = "stream.acknet.example";
						HandledAt["smN"] = atNow;
						SetNetForTest("stream-net-2");
						AckWatchClient("smN", 100, 1000u, 40044, at0);
						bool ackNetEarly = AckWatchTick(at0 + 15000000L) == null;
						List<AckStall> ackNet = AckWatchTick(at0 + 21000000L);
						SetNetForTest(smNet);
						smAckTtfbNet = ackNetEarly && ackNet != null && ackNet.Count == 1 && ackNet[0].Host == "stream.acknet.example";
						// 14) TTFB учится и при StreamConfirm=0: ответ сервера через 2500 мс → порог 4000 (клип), не 2000
						HandledHosts["smD2"] = "stream.ackdata.example";
						HandledAt["smD2"] = atNow;
						StreamConfirmOn = false;
						AckWatchServerData("smD2", "stream.ackdata.example", 40045, at0 + 25000000L);
						AckWatchClient("smD2", 100, 1000u, 40045, at0 + 26000000L);
						bool ackDataEarly = AckWatchTick(at0 + 61000000L) == null;
						List<AckStall> ackData = AckWatchTick(at0 + 67000000L);
						StreamConfirmOn = true;
						smAckData = ackDataEarly && ackData != null && ackData.Count == 1 && ackData[0].Host == "stream.ackdata.example" && ackData[0].UnackedMs >= 4000;
						// 15) приём соединения фиксируется в MarkDone: старый поток после смены приёма хоста не валит новый приём
						SetHostTrick("stream.acktrick.example", 1, smNet);
						HandledHosts["smTk"] = "stream.acktrick.example";
						HandledAt["smTk"] = atNow;
						HandledTrick["smTk"] = 1;
						SetHostTrick("stream.acktrick.example", 3, smNet);
						AckWatchClient("smTk", 100, 1000u, 40046, at0);
						List<AckStall> ackTrick = AckWatchTick(at0 + 21000000L);
						if (ackTrick != null && ackTrick.Count == 1)
						{
							smAckTrickEv = ackTrick[0];
						}
						smAckTrick = smAckTrickEv != null && smAckTrickEv.Host == "stream.acktrick.example" && smAckTrickEv.Trick == 1;
						// 16) старый ACK не откатывает уже подтверждённое: 1100, затем 1050 → MaxAck 1100, остаток 100 Б
						HandledHosts["smOld"] = "stream.ackold.example";
						HandledAt["smOld"] = atNow;
						AckWatchClient("smOld", 200, 1000u, 40047, at0);
						AckWatchServerAck("smOld", 1100u, at0 + 50000000L);
						AckWatchServerAck("smOld", 1050u, at0 + 60000000L);
						List<AckStall> ackOld = AckWatchTick(at0 + 260000000L);
						smAckOld = ackOld != null && ackOld.Count == 1 && ackOld[0].Host == "stream.ackold.example" && ackOld[0].MaxAck == 1100u && ackOld[0].UnackedBytes == 100;
						// 17) ACK меньше начала наблюдаемых данных (от прошлого соединения на том же 4-tuple) не принимается
						HandledHosts["smStaleAck"] = "stream.ackstaleack.example";
						HandledAt["smStaleAck"] = atNow;
						AckWatchClient("smStaleAck", 100, 1000u, 40048, at0);
						AckWatchServerAck("smStaleAck", 500u, at0 + 50000000L);
						List<AckStall> ackStaleA = AckWatchTick(at0 + 260000000L);
						smAckStaleAck = ackStaleA != null && ackStaleA.Count == 1 && ackStaleA[0].Host == "stream.ackstaleack.example" && ackStaleA[0].MaxAck == 0u && ackStaleA[0].UnackedBytes == 100;
						// 18) probe-порт исключается из ACK-наблюдателя
						BeginProbe("stream.ackprobe.example", 1, 49153);
						HandledHosts["smPr"] = "stream.ackprobe.example";
						HandledAt["smPr"] = atNow;
						AckWatchClient("smPr", 100, 1000u, 49153, at0);
						bool ackProbe = AckWatchTick(at0 + 260000000L) == null;
						EndProbe();
						smAckProbe = ackProbe;
						// 19) MarkDone с handled=false снимает ACK-учёт потока
						HandledHosts["smClean"] = "stream.ackclean.example";
						HandledAt["smClean"] = atNow;
						AckWatchClient("smClean", 100, 1000u, 40049, at0);
						MarkDone("smClean", null, false, 0u, null);
						bool ackClean = AckWatchTick(at0 + 260000000L) == null;
						smAckClean = ackClean;
						// 20) первый HTTP-запрос: после MarkDone(handled) поток учитывается ACK-наблюдателем
						MarkDone("smHttp", null, true, 1000u, "stream.ackhttp.example");
						AckWatchClient("smHttp", 100, 1000u, 40050, at0);
						List<AckStall> ackHttp = AckWatchTick(at0 + 260000000L);
						smAckHttp = ackHttp != null && ackHttp.Count == 1 && ackHttp[0].Host == "stream.ackhttp.example";
						// 21) сквозной путь TryPayload→TryHttp: первый запрос ставит поток на ACK-учёт с длиной запроса до MarkDone
						byte[] hpText = Encoding.ASCII.GetBytes("GET / HTTP/1.1\r\nHost: www.youtube.com\r\n\r\n");
						byte[] hpPkt = new byte[20 + 20 + hpText.Length];
						hpPkt[0] = 0x45;
						hpPkt[2] = (byte)(hpPkt.Length >> 8);
						hpPkt[3] = (byte)(hpPkt.Length & 0xFF);
						hpPkt[8] = 64;
						hpPkt[9] = 6;
						hpPkt[12] = 10;
						hpPkt[15] = 2;
						hpPkt[16] = 10;
						hpPkt[19] = 3;
						hpPkt[20] = 0x9C;
						hpPkt[21] = 0x73;
						hpPkt[22] = 0x01;
						hpPkt[23] = 0xBB;
						hpPkt[24] = 0x00;
						hpPkt[25] = 0x00;
						hpPkt[26] = 0x13;
						hpPkt[27] = 0x88;
						hpPkt[32] = 0x50;
						hpPkt[33] = 0x18;
						hpPkt[34] = 0xFF;
						hpPkt[35] = 0xFF;
						Buffer.BlockCopy(hpText, 0, hpPkt, 40, hpText.Length);
						string hpKey = FlowKey(hpPkt, 20);
						HandledHosts.Remove(hpKey);
						HandledAt.Remove(hpKey);
						HandledTrick.Remove(hpKey);
						List<TestSeg> hpSink = new List<TestSeg>();
						_testSink = hpSink;
						string[] hpTargetsOld = _targets;
						_targets = new string[] { "youtube.com" };
						try
						{
							TryPayload(hpPkt, (uint)hpPkt.Length, new byte[80], 20, 20);
						}
						finally
						{
							_testSink = null;
							_targets = hpTargetsOld;
						}
						List<AckStall> ackTry = AckWatchTick(DateTime.UtcNow.Ticks + 260000000L);
						smAckTryHttp = hpSink.Count > 0 && HandledHosts.ContainsKey(hpKey) && HandledHosts[hpKey] == "www.youtube.com" && ackTry != null && ackTry.Count == 1 && ackTry[0].Host == "www.youtube.com" && ackTry[0].UnackedBytes == hpText.Length && HandledTrick.ContainsKey(hpKey) && HandledTrick[hpKey] == ackTry[0].Trick;
					}
					// 9) событие применяется как stall: приём 1 (fake) → 3; устаревшее событие старого приёма — мимо
					if (smAckEv != null)
					{
						AckApplyStall(smAckEv);
					}
					bool smAckFail = GetHostTrick("stream.ack.example") == 3;
					AckApplyStall(new AckStall { Host = "stream.ack.example", Trick = 1, UnackedMs = 2500, UnackedBytes = 100 });
					bool smAckStale = GetHostTrick("stream.ack.example") == 3;
					if (smAckTrickEv != null)
					{
						AckApplyStall(smAckTrickEv);
					}
					bool smAckTrickOk = smAckTrick && GetHostTrick("stream.acktrick.example") == 3;
					// 10) массовый затык: несколько разных хостов в одной пачке — не отказ приёма и не волна
					bool smBurst;
					{
						ResetWaveForTest();
						SetHostTrick("burst-a.example", 1);
						SetHostTrick("burst-b.example", 1);
						SetHostTrick("burst-c.example", 1);
						NoteHostFail("burst-a.example");
						NoteHostFail("burst-b.example");
						bool burstTwo = !InWave;
						long burstNow = DateTime.UtcNow.Ticks;
						List<StreamStall> burstStalls = new List<StreamStall>();
						burstStalls.Add(new StreamStall { Host = "burst-a.example", Trick = 1, Bytes = 0, ElapsedMs = 3300 });
						burstStalls.Add(new StreamStall { Host = "burst-b.example", Trick = 1, Bytes = 0, ElapsedMs = 3300 });
						burstStalls.Add(new StreamStall { Host = "burst-c.example", Trick = 1, Bytes = 0, ElapsedMs = 3300 });
						bool burstSuppress = StallBurstBatch(burstStalls, null, burstNow);
						bool burstActive = StallBurstActive(burstNow);
						NoteHostFail("burst-d.example");
						NoteHostFail("burst-e.example");
						NoteHostFail("burst-f.example");
						bool burstNoWave = !InWave;
						List<StreamStall> burstSingle = new List<StreamStall>();
						burstSingle.Add(new StreamStall { Host = "burst-g.example", Trick = 1, Bytes = 0, ElapsedMs = 3300 });
						bool burstQuiet = StallBurstBatch(burstSingle, null, burstNow + 10000000L);
						bool burstLater = !StallBurstBatch(burstSingle, null, burstNow + 160000000L);
						bool burstEnded = !StallBurstActive(burstNow + 160000000L);
						ResetWaveForTest();
						smBurst = burstTwo && burstSuppress && burstActive && burstNoWave && burstQuiet && burstLater && burstEnded && !InWave && GetHostTrick("burst-a.example") == 1;
					}
					// 11) пассивный рейтинг приёмов (2.31.10): EWMA, затухание, порядок кандидатов, сохранение, старый файл без [metrics]
					bool smMet;
					string metWhy = "";
					{
						StrategyMetrics.Clear();
						string mNet = LocalNet;
						StrategyMetrics.NoteOutcome(mNet, "metrics.example", 3, true, 120.0, 500000.0, 900.0);
						StrategyMetrics.NoteOutcome(mNet, "metrics.example", 3, true, 180.0, 300000.0, 1100.0);
						bool metEwma = Math.Abs(StrategyMetrics.TtfbForTest("metrics.example", 3) - 135.0) < 0.01;
						double scGood = StrategyMetrics.Score(mNet, "metrics.example", 3);
						double scUnknown = StrategyMetrics.Score(mNet, "metrics.example", 0);
						bool metGood = scGood > scUnknown + 0.1;
						StrategyMetrics.NoteOutcome(mNet, "metrics.example", 0, false, 0.0, 0.0, 0.0);
						StrategyMetrics.NoteOutcome(mNet, "metrics.example", 0, false, 0.0, 0.0, 0.0);
						bool metBad = StrategyMetrics.Score(mNet, "metrics.example", 0) < 0.5;
						string metDesc = StrategyMetrics.Describe("metrics.example", 3);
						bool metDescOk = metDesc.IndexOf("TTFB ~135", StringComparison.Ordinal) >= 0 && metDesc.IndexOf("успехов 2", StringComparison.Ordinal) >= 0;
						StrategyMetrics.AgeForTest(mNet, "metrics.example", 3, 72.0 * 3600.0);
						double scAged = StrategyMetrics.Score(mNet, "metrics.example", 3);
						bool metDecay = scAged < scGood && scAged > 0.5;
						StrategyState.AddCandidate("metrics.example", 0, mNet);
						StrategyState.AddCandidate("metrics.example", 3, mNet);
						int[] metCand = StrategyState.CandidatesFor("metrics.example", mNet);
						bool metOrder = metCand.Length == 2 && metCand[0] == 3 && metCand[1] == 0;
						StrategyState.AddCandidate("metrics2.example", 5, mNet);
						StrategyState.AddCandidate("metrics2.example", 1, mNet);
						int[] metCand2 = StrategyState.CandidatesFor("metrics2.example", mNet);
						bool metStable = metCand2.Length == 2 && metCand2[0] == 5 && metCand2[1] == 1;
						// имя с '|' и с переводом строки не должно ломать построчный формат файла состояния (MINOR DeepSeek 29.12.2026)
						StrategyMetrics.NoteOutcome(mNet, "pipe|host.example", 7, true, 50.0, 100000.0, 200.0);
						StrategyMetrics.NoteOutcome(mNet, "bad\nhost.example", 7, true, 50.0, 100000.0, 200.0);
						bool metSaved = StrategyState.Save();
						StrategyState.Load();
						double scLoaded = StrategyMetrics.Score(mNet, "metrics.example", 3);
						bool metPersist = metSaved && Math.Abs(scLoaded - scAged) < 0.02 && StrategyMetrics.Count == 3;
						bool metPipe = StrategyMetrics.Score(mNet, "pipe|host.example", 7) > 0.5;
						string metNetWas = LocalNet;
						// PublishNetKey добавляет префикс "v2:" — сохраняем его, меняем только регистр
						string metUpper = mNet.StartsWith("v2:", StringComparison.Ordinal) ? "v2:" + mNet.Substring(3).ToUpperInvariant() : mNet.ToUpperInvariant();
						SetNetForTest(metUpper);
						int metSnapCount = StrategyMetrics.Snapshot(50).Length;
						SetNetForTest(metNetWas);
						bool metSnapCase = metSnapCount == 3;
						bool metOld = false;
						string metPath = Path.Combine(StoreDirOverride, StrategyState.StateFileName);
						string metText = File.ReadAllText(metPath);
						int metCut = metText.IndexOf("[metrics]", StringComparison.Ordinal);
						if (metCut > 0)
						{
							File.WriteAllText(metPath, metText.Substring(0, metCut), new UTF8Encoding(false));
							StrategyState.Load();
							int[] metOldCand = StrategyState.CandidatesFor("metrics.example", mNet);
							metOld = metOldCand.Length == 2 && StrategyMetrics.Count == 0;
						}
						// битая строка [metrics] откатывает состояние на снимки, кандидаты остаются
						bool metBroken = false;
						if (metCut > 0)
						{
							File.WriteAllText(metPath, metText.Insert(metCut + "[metrics]".Length, "\nbroken|line"), new UTF8Encoding(false));
							StrategyState.Load();
							// откат уходит на .bak или снимки (что новее) — важно, что состояние цело и кандидаты на месте
							metBroken = StrategyState.CandidatesFor("metrics.example", mNet).Length == 2 && (StrategyMetrics.Count == 0 || StrategyMetrics.Count == 3);
						}
						// лимит 4096 записей: лишняя вытесняет самую старую
						StrategyMetrics.Clear();
						for (int pi = 0; pi < 4200; pi++)
						{
							StrategyMetrics.NoteOutcome(mNet, "prune.example", pi, true, 10.0, 1000.0, 100.0);
						}
						bool metPrune = StrategyMetrics.Count == 4096;
						StrategyMetrics.Clear();
						smMet = metEwma && metGood && metBad && metDescOk && metDecay && metOrder && metStable && metPersist && metOld && metPipe && metSnapCase && metBroken && metPrune;
						metWhy = " ewma=" + metEwma + " good=" + metGood + " bad=" + metBad + " desc=" + metDescOk + " decay=" + metDecay + " order=" + metOrder + " stable=" + metStable + " persist=" + metPersist + " old=" + metOld + " pipe=" + metPipe + " snap=" + metSnapCase + "/" + metSnapCount + " broken=" + metBroken + " prune=" + metPrune;
					}
					// 2.31.12: диагностика соединения — классификатор, таблица «исход → приёмы», секция [diag]
					bool smDiag;
					string diagWhy = "";
					{
						string dNet = LocalNet;
						DpiDiag.Outcome dRH = DpiDiag.Outcome.ResetAtHello, dRA = DpiDiag.Outcome.ResetAfterHello, dST = DpiDiag.Outcome.StallAfterHello;
						bool dCls = DpiDiag.Classify(true, false, false, false, true, false) == dRH
							&& DpiDiag.Classify(true, false, false, false, false, true) == DpiDiag.Outcome.NoAnswer
							&& DpiDiag.Classify(true, true, false, false, true, false) == dRA
							&& DpiDiag.Classify(true, true, false, false, false, true) == dST
							&& DpiDiag.Classify(true, true, false, true, false, false) == DpiDiag.Outcome.Truncated
							&& DpiDiag.Classify(true, true, true, true, false, false) == DpiDiag.Outcome.Ok
							&& DpiDiag.Classify(false, false, false, false, false, true) == DpiDiag.Outcome.ConnectFailed
							&& DpiDiag.Classify(true, true, true, true, false, true) == DpiDiag.Outcome.Ok
							&& DpiDiag.Classify(true, true, false, true, false, true) == dST          // данные были, потом таймаут
							&& DpiDiag.Classify(true, true, false, true, true, false) == DpiDiag.Outcome.Truncated;   // данные были, потом обрыв
						bool dIsDpi = DpiDiag.IsDpi(dRH) && DpiDiag.IsDpi(dRA) && DpiDiag.IsDpi(dST) && DpiDiag.IsDpi(DpiDiag.Outcome.Truncated)
							&& !DpiDiag.IsDpi(DpiDiag.Outcome.NoAnswer) && !DpiDiag.IsDpi(DpiDiag.Outcome.ConnectFailed) && !DpiDiag.IsDpi(DpiDiag.Outcome.Ok) && !DpiDiag.IsDpi(DpiDiag.Outcome.None);
						bool dHope = DpiDiag.Hopeless(DpiDiag.Outcome.ConnectFailed) && !DpiDiag.Hopeless(dRH) && !DpiDiag.Hopeless(DpiDiag.Outcome.NoAnswer) && !DpiDiag.Hopeless(DpiDiag.Outcome.Ok);
						int[] dO1 = DpiDiag.OrderFor(dST, true);
						int[] dO2 = DpiDiag.OrderFor(dRA, false);
						int[] dO3 = DpiDiag.OrderFor(DpiDiag.Outcome.ConnectFailed, true);
						int[] dO4 = DpiDiag.OrderFor(DpiDiag.Outcome.Ok, false);
						bool dOrd = dO1.Length == 9 && dO1[0] == 3 && dO1[1] == 4 && dO1[2] == 15
							&& dO2.Length == 6 && dO2[0] == 3 && dO2[1] == 4 && dO2[2] == 5 && dO2[5] == 0
							&& dO3.Length == 9 && dO3[0] == 3 && dO3[5] == 6
							&& dO4.Length == 6 && dO4[0] == 3 && dO4[1] == 0;
						int[] dOR = DpiDiag.OrderFor(dRH, false);
						bool dOrdReset = dOR.Length == 6 && dOR[0] == 0 && dOR[1] == 1 && dOR[5] == 4;
						int[] dRe = DpiDiag.ReorderAfterDiag(new int[] { 3, 0, 1, 4, 5, 6 }, dST, false, 3, new HashSet<int> { 3, 0 });
						int[] dRe2 = DpiDiag.ReorderAfterDiag(new int[] { 3, 0, 1, 4, 5, 6 }, dST, true, 3, new HashSet<int> { 3, 4, 0 });
						bool dReorder = dRe.Length == 4 && dRe[0] == 4 && dRe[1] == 5 && dRe[2] == 6 && dRe[3] == 1
							&& dRe2.Length == 6 && dRe2[0] == 15 && dRe2[5] == 1;
						// ошибки пробы: TLS-ошибка без обрыва — не DPI, чистый FIN не считается обрывом
						bool dEx = MainForm.ProbeFailureKind(new System.Security.Authentication.AuthenticationException("tls")) == 0
							&& MainForm.ProbeFailureKind(new System.IO.IOException("io")) == 2
							&& MainForm.ProbeFailureKind(new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionReset)) == 2
							&& MainForm.ProbeFailureKind(new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.TimedOut)) == 1;
						bool dDesc = DpiDiag.Describe(dRH).IndexOf("ClientHello", StringComparison.Ordinal) >= 0
							&& DpiDiag.Describe(dST).IndexOf("поток", StringComparison.Ordinal) >= 0
							&& DpiDiag.Describe(DpiDiag.Outcome.ConnectFailed).Length > 0
							&& DpiDiag.Describe(DpiDiag.Outcome.None).Length > 0;
						bool dValid = DpiDiag.ValidLine("net|host.example|2|3|100") && !DpiDiag.ValidLine("net|host.example|9|3|100")
							&& !DpiDiag.ValidLine("net|host.example|1|3|100") && !DpiDiag.ValidLine("net|host.example|6|3|100") && !DpiDiag.ValidLine("net|host.example|7|3|100")
							&& !DpiDiag.ValidLine("net|host.example|2|3") && !DpiDiag.ValidLine("|host.example|2|3|100")
							&& !DpiDiag.ValidLine("net|host.example|-1|3|100") && !DpiDiag.ValidLine("net|host.example|2|x|100");
						DpiDiag.Clear();
						DpiDiag.Note(dNet, "diag.example", 3, dRH);
						DpiDiag.Note(dNet, "diag.example", 4, dST);          // перезапись последнего исхода
						DpiDiag.Note(dNet, "diag.example", 5, DpiDiag.Outcome.Ok);   // не подпись DPI — не пишется
						DpiDiag.Note(dNet, "diag3.example", 5, DpiDiag.Outcome.NoAnswer);      // не подпись DPI — не пишется
						DpiDiag.Note(dNet, "diag4.example", 5, DpiDiag.Outcome.ConnectFailed); // не подпись DPI — не пишется
						DpiDiag.Note("", "diag5.example", 5, dRH);                            // пустая сеть отвергается ValidLine — не пишется
						bool dNote = DpiDiag.Count == 1 && DpiDiag.LastFor(dNet, "diag.example") == dST;
						DpiDiag.Note(dNet, "diag2.example", 5, dRA);
						bool dSaved = StrategyState.Save();
						StrategyState.Load();
						bool dPersist = dSaved && DpiDiag.Count == 2 && DpiDiag.LastFor(dNet, "diag.example") == dST && DpiDiag.LastFor(dNet, "diag2.example") == dRA;
						DpiDiag.AgeForTest(dNet, "diag2.example", DpiDiag.TtlSec + 10);
						bool dTtl = DpiDiag.LastFor(dNet, "diag2.example") == DpiDiag.Outcome.None;
						DpiDiag.Note(dNet, "diag2.example", 5, dRA);
						bool dSaved2 = StrategyState.Save();
						// старый файл без [diag] читается: диагностика пуста, кандидаты целы
						bool dOld = false;
						string dPath = Path.Combine(StoreDirOverride, StrategyState.StateFileName);
						string dText = File.ReadAllText(dPath);
						int dCut = dText.IndexOf("[diag]", StringComparison.Ordinal);
						if (dCut > 0)
						{
							File.WriteAllText(dPath, dText.Substring(0, dCut), new UTF8Encoding(false));
							StrategyState.Load();
							dOld = DpiDiag.Count == 0 && StrategyState.CandidatesFor("metrics.example", dNet).Length == 2;
						}
						// битая строка [diag] откатывает состояние на снимки старых файлов; диагностика — best-effort и остаётся пустой
						bool dBroken = false;
						if (dSaved2 && dCut > 0)
						{
							File.WriteAllText(dPath, dText.Insert(dCut + "[diag]".Length, "\nbroken|line"), new UTF8Encoding(false));
							StrategyState.Load();
							dBroken = StrategyState.CandidatesFor("metrics.example", dNet).Length == 2 && DpiDiag.Count == 0;
						}
						// лимит записей: лишние вытесняют самые старые
						DpiDiag.Clear();
						for (int di = 0; di < DpiDiag.MaxEntries + 8; di++) DpiDiag.Note(dNet, "prune" + di + ".example", 3, dRA);
						bool dPrune = DpiDiag.Count == DpiDiag.MaxEntries;
						DpiDiag.Clear();
						smDiag = dCls && dIsDpi && dHope && dOrd && dOrdReset && dReorder && dEx && dDesc && dValid && dNote && dPersist && dTtl && dOld && dBroken && dPrune;
						diagWhy = " cls=" + dCls + " isdpi=" + dIsDpi + " hope=" + dHope + " ord=" + dOrd + "/" + dOrdReset + " reorder=" + dReorder + " ex=" + dEx + " desc=" + dDesc + " valid=" + dValid + " note=" + dNote + " persist=" + dPersist + " ttl=" + dTtl + " old=" + dOld + " broken=" + dBroken + " prune=" + dPrune + " count=" + DpiDiag.Count;
					}
					// 2.31.10: локальные порты релея — счётчик ссылок; после снятия порт свободен
					bool smPorts = false;
					try
					{
						int spPort = 65531;
						RelayMarkLocalPort(spPort);
						RelayMarkLocalPort(spPort);
						bool spOn1 = IsRelayLocalPort(spPort);
						RelayUnmarkLocalPort(spPort);
						bool spOn2 = IsRelayLocalPort(spPort);
						RelayUnmarkLocalPort(spPort);
						bool spOff = !IsRelayLocalPort(spPort);
						// helper, которым ретрай и finally снимают порт: обнуляет переменную, повторно не снимает
						int spVar = spPort;
						RelayMarkLocalPort(spVar);
						RelayDropLocalPort(ref spVar);
						bool spDropped = spVar == -1 && !IsRelayLocalPort(spPort);
						RelayDropLocalPort(ref spVar);
						smPorts = spOn1 && spOn2 && spOff && spDropped;
					}
					catch
					{
					}
					// 2.31.11: гонка IP в релее на локальных слушателях: молчащий, мёртвый, медленный и быстрый
					// кандидаты; побеждает первый ответивший, проигравшие закрываются, соединения не текут.
					bool smRace = false;
					string smRaceWhy = "";
					try
					{
						bool raceOnBefore = RelayOn;
						int racePortBefore = RelayPortForTest;
						TcpListener raceFast = null;
						TcpListener raceSlow = null;
						TcpListener raceSilent = null;
						TcpListener raceSilent2 = null; 						TcpListener raceLate2 = null;
						try
						{
							RelayOn = true;
							// один свободный порт на всех слушателей: кандидаты различаются адресами 127.0.0.x
							TcpListener probe = new TcpListener(IPAddress.Any, 0);
							probe.Start();
							int racePort = ((IPEndPoint)probe.LocalEndpoint).Port;
							probe.Stop();
							RelayPortForTest = racePort;
							raceFast = new TcpListener(IPAddress.Parse("127.0.0.1"), racePort);
							raceSlow = new TcpListener(IPAddress.Parse("127.0.0.2"), racePort);
							raceSilent = new TcpListener(IPAddress.Parse("127.0.0.3"), racePort);
							raceFast.Start();
							raceSlow.Start();
							raceSilent.Start();
							raceSilent2 = new TcpListener(IPAddress.Parse("127.0.0.5"), racePort); 							raceLate2 = new TcpListener(IPAddress.Parse("127.0.0.6"), racePort); 							raceSilent2.Start(); 							raceLate2.Start(); 							TcpListener raceSilent2L = raceSilent2; 							TcpListener raceLate2L = raceLate2;
							TcpListener raceFastL = raceFast;
							TcpListener raceSlowL = raceSlow;
							TcpListener raceSilentL = raceSilent;
							Thread raceT1 = new Thread(new ThreadStart(delegate
							{
								try
								{
									TcpClient c = raceFastL.AcceptTcpClient();
									NetworkStream s = c.GetStream();
									byte[] rb = new byte[4096];
									s.Read(rb, 0, rb.Length);
									s.Write(new byte[] { 79, 75 }, 0, 2);
									Thread.Sleep(1500);
									c.Close();
								}
								catch
								{
								}
							}));
							raceT1.IsBackground = true;
							raceT1.Start();
							Thread raceT2 = new Thread(new ThreadStart(delegate
							{
								try
								{
									TcpClient c = raceSlowL.AcceptTcpClient();
									NetworkStream s = c.GetStream();
									byte[] rb = new byte[4096];
									s.Read(rb, 0, rb.Length);
									Thread.Sleep(400);
									s.Write(new byte[] { 83, 76 }, 0, 2);
									Thread.Sleep(1500);
									c.Close();
								}
								catch
								{
								}
							}));
							raceT2.IsBackground = true;
							raceT2.Start();
							Thread raceT3 = new Thread(new ThreadStart(delegate
							{
								// Два подключения: первое — проигравший в гонке (его закроют), второе — keepWaiting:
								// ответ приходит позже таймаута, и соединение должно его дождаться.
								for (int raceN = 0; raceN < 2; raceN++)
								{
									try
									{
										TcpClient c = raceSilentL.AcceptTcpClient();
										NetworkStream s = c.GetStream();
										byte[] rb = new byte[4096];
										s.Read(rb, 0, rb.Length);
										Thread.Sleep(1200);
										try
										{
											s.Write(new byte[] { 76, 65, 84, 69 }, 0, 4);
										}
										catch
										{
										}
										Thread.Sleep(300);
										try
										{
											c.Close();
										}
										catch
										{
										}
									}
									catch
									{
									}
								}
							}));
							raceT3.IsBackground = true;
							raceT3.Start();
							Thread raceT4 = new Thread(new ThreadStart(delegate 							{ 								try 								{ 									TcpClient c = raceSilent2L.AcceptTcpClient(); 									NetworkStream s = c.GetStream(); 									byte[] rb = new byte[4096]; 									s.Read(rb, 0, rb.Length); 									Thread.Sleep(1200); 									try { s.Write(new byte[] { 76, 65, 84, 69 }, 0, 4); } catch { } 									Thread.Sleep(300); 									try { c.Close(); } catch { } 								} 								catch 								{ 								} 							})); 							raceT4.IsBackground = true; 							raceT4.Start(); 							Thread raceT5 = new Thread(new ThreadStart(delegate 							{ 								try 								{ 									TcpClient c = raceLate2L.AcceptTcpClient(); 									NetworkStream s = c.GetStream(); 									byte[] rb = new byte[4096]; 									s.Read(rb, 0, rb.Length); 									Thread.Sleep(300); 									try { s.Write(new byte[] { 83, 76 }, 0, 2); } catch { } 									Thread.Sleep(300); 									try { c.Close(); } catch { } 								} 								catch 								{ 								} 							})); 							raceT5.IsBackground = true; 							raceT5.Start();
							byte[] raceHello = new byte[] { 22, 3, 1, 0, 5, 1, 2, 3, 4, 5 };
							List<IPAddress> raceRound = new List<IPAddress>();
							raceRound.Add(IPAddress.Parse("127.0.0.3"));
							raceRound.Add(IPAddress.Parse("127.0.0.4"));
							raceRound.Add(IPAddress.Parse("127.0.0.2"));
							raceRound.Add(IPAddress.Parse("127.0.0.1"));
				RelayRaceAttempt raceWin = RelayRaceRound(raceRound, raceHello, raceHello.Length, 800, DateTime.UtcNow.AddSeconds(6), false, false);
							bool racePick = raceWin != null && raceWin.FirstN == 2 && raceWin.FirstBuf != null && raceWin.FirstBuf[0] == 79 && raceWin.FirstBuf[1] == 75 && raceWin.Ip.Equals(IPAddress.Parse("127.0.0.1")) && !raceWin.KeepWaiting;
							RelayRaceClose(raceWin);
							List<IPAddress> raceWait = new List<IPAddress>();
							raceWait.Add(IPAddress.Parse("127.0.0.3"));
				RelayRaceAttempt raceWaitWin = RelayRaceRound(raceWait, raceHello, raceHello.Length, 200, DateTime.UtcNow.AddSeconds(6), true, false);
							bool raceKeep = raceWaitWin != null && raceWaitWin.FirstN == 0 && raceWaitWin.KeepWaiting && raceWaitWin.Stream != null && raceWaitWin.Tcp != null;
							bool raceLate = false;
							if (raceKeep)
							{
								try
								{
									// Сервер молчал дольше таймаута (200 мс) и ответил позже — keepWaiting-соединение должно это принять.
									raceWaitWin.Stream.ReadTimeout = 4000;
									byte[] lateBuf = new byte[16];
									int lateN = raceWaitWin.Stream.Read(lateBuf, 0, lateBuf.Length);
									raceLate = lateN == 4 && lateBuf[0] == 76 && lateBuf[1] == 65 && lateBuf[2] == 84 && lateBuf[3] == 69;
								}
								catch
								{
									raceLate = false;
								}
							}
							RelayRaceClose(raceWaitWin);
							List<IPAddress> raceDead = new List<IPAddress>();
							raceDead.Add(IPAddress.Parse("127.0.0.4"));
				RelayRaceAttempt raceDeadWin = RelayRaceRound(raceDead, raceHello, raceHello.Length, 200, DateTime.UtcNow.AddSeconds(4), false, false);
							bool raceDeadOk = raceDeadWin == null;
							List<IPAddress> raceFall = new List<IPAddress>(); 							raceFall.Add(IPAddress.Parse("127.0.0.5")); 							raceFall.Add(IPAddress.Parse("127.0.0.6")); 							RelayRaceAttempt raceFallWin = RelayRaceRound(raceFall, raceHello, raceHello.Length, 200, DateTime.UtcNow.AddSeconds(4), true, false); 							bool raceFallOk = raceFallWin != null && !raceFallWin.KeepWaiting && raceFallWin.FirstN == 2 && raceFallWin.FirstBuf != null 								&& raceFallWin.FirstBuf[0] == 83 && raceFallWin.FirstBuf[1] == 76 && raceFallWin.Ip.Equals(IPAddress.Parse("127.0.0.6")); 							RelayRaceClose(raceFallWin);
							bool raceClean = RelayClientsForTest == 0;
							smRace = racePick && raceKeep && raceLate && raceDeadOk && raceFallOk && raceClean;
							smRaceWhy = " pick=" + racePick + " keep=" + raceKeep + " late=" + raceLate + " dead=" + raceDeadOk + " fall=" + raceFallOk + " clean=" + raceClean + " clients=" + RelayClientsForTest;
						}
						finally
						{
							try
							{
								if (raceFast != null)
								{
									raceFast.Stop();
								}
								if (raceSlow != null)
								{
									raceSlow.Stop();
								}
								if (raceSilent != null) 								{ 									raceSilent.Stop(); 								} 								if (raceSilent2 != null) 								{ 									raceSilent2.Stop(); 								} 								if (raceLate2 != null) 								{ 									raceLate2.Stop(); 								}
							}
							catch
							{
							}
							RelayPortForTest = racePortBefore;
							RelayOn = raceOnBefore;
						}
					}
			catch (Exception exRace)
			{
				smRaceWhy = " ex=" + exRace.GetType().Name;
			}
			// 2.31.13: локальный релей — DNS-ответ 127.0.0.1, DNS-запрос для своего резолва, разбор ответа, флаг настроек
			bool smLocal = false;
			string localWhy = "";
			{
				string[] lTargetsOld = _targets;
				try
				{
					_targets = new string[] { "youtube.com" };
					byte[] lq = new byte[20 + 8 + 12 + 17 + 4];
					lq[0] = 0x45;
					lq[9] = 17;
					lq[12] = 10; lq[13] = 0; lq[14] = 0; lq[15] = 5;
					lq[16] = 10; lq[17] = 0; lq[18] = 0; lq[19] = 1;
					lq[20] = 0xC0; lq[21] = 0x01; lq[22] = 0; lq[23] = 53;
					lq[28] = 0xAB; lq[29] = 0xCD; lq[30] = 1; lq[33] = 1;
					byte[] lLabels = new byte[] { 3, (byte)'w', (byte)'w', (byte)'w', 7, (byte)'y', (byte)'o', (byte)'u', (byte)'t', (byte)'u', (byte)'b', (byte)'e', 3, (byte)'c', (byte)'o', (byte)'m', 0 };
					Buffer.BlockCopy(lLabels, 0, lq, 40, lLabels.Length);
					int lp = 40 + lLabels.Length;
					lq[lp + 1] = 1;
					lq[lp + 3] = 1;
					int lqLen = lp + 4;
					int lPktLen;
					string lHost;
					byte[] lPkt = TricksterEngine.BuildLocalRelayDnsPacket(lq, lqLen, out lPktLen, out lHost);
					int lRespLen = lPktLen - 28;
					bool lA = lPkt != null && lHost == "www.youtube.com" && lPktLen == 20 + 8 + 12 + (lLabels.Length + 4) + 16
						&& lPkt[9] == 17
						&& lPkt[12] == 10 && lPkt[13] == 0 && lPkt[14] == 0 && lPkt[15] == 1
						&& lPkt[16] == 10 && lPkt[17] == 0 && lPkt[18] == 0 && lPkt[19] == 5
						&& lPkt[20] == 0 && lPkt[21] == 53 && lPkt[22] == 0xC0 && lPkt[23] == 0x01
						&& lPkt[24] == (byte)((8 + lRespLen) >> 8) && lPkt[25] == (byte)((8 + lRespLen) & 0xFF)
						&& lPkt[28] == 0xAB && lPkt[29] == 0xCD
						&& lPkt[lPktLen - 4] == 127 && lPkt[lPktLen - 3] == 0 && lPkt[lPktLen - 2] == 0 && lPkt[lPktLen - 1] == 1;
					// DNS-запрос для резолва самого релея: id, флаги, один вопрос A
					byte[] lQuery = TricksterEngine.BuildDnsQuery("rr1.googlevideo.com", 0xBEEF);
					bool lB = lQuery != null && lQuery.Length == 12 + 21 + 4
						&& lQuery[0] == 0xBE && lQuery[1] == 0xEF && lQuery[2] == 1 && lQuery[5] == 1 && lQuery[7] == 0
						&& lQuery[12] == 3 && lQuery[16] == 11 && lQuery[17] == (byte)'g'
						&& lQuery[lQuery.Length - 4] == 0 && lQuery[lQuery.Length - 3] == 1 && lQuery[lQuery.Length - 2] == 0 && lQuery[lQuery.Length - 1] == 1
						&& TricksterEngine.BuildDnsQuery("", 1) == null && TricksterEngine.BuildDnsQuery("a..b", 1) == null;
					// разбор ответа: CNAME + два A + AAAA (игнорируется)
					List<byte> lResp = new List<byte>();
					lResp.AddRange(new byte[] { 0x12, 0x34, 0x81, 0x80, 0, 1, 0, 4, 0, 0, 0, 0 });
					lResp.AddRange(lLabels);
					lResp.AddRange(new byte[] { 0, 1, 0, 1 });
					lResp.AddRange(new byte[] { 0xC0, 0x0C, 0, 5, 0, 1, 0, 0, 0, 30, 0, 2, 0xC0, 0x0C });
					lResp.AddRange(new byte[] { 0xC0, 0x0C, 0, 1, 0, 1, 0, 0, 0, 30, 0, 4, 142, 250, 1, 1 });
					lResp.AddRange(new byte[] { 0xC0, 0x0C, 0, 1, 0, 1, 0, 0, 0, 30, 0, 4, 142, 250, 1, 2 });
					lResp.AddRange(new byte[] { 0xC0, 0x0C, 0, 28, 0, 1, 0, 0, 0, 30, 0, 16, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1 });
					byte[] lRespArr = lResp.ToArray();
					List<IPAddress> lAddrs = new List<IPAddress>();
					TricksterEngine.ParseDnsAnswers(lRespArr, lRespArr.Length, lAddrs);
					bool lC = lAddrs.Count == 2
						&& lAddrs[0].Equals(IPAddress.Parse("142.250.1.1"))
						&& lAddrs[1].Equals(IPAddress.Parse("142.250.1.2"));
					List<IPAddress> lShort = new List<IPAddress>();
					TricksterEngine.ParseDnsAnswers(lRespArr, 14, lShort);
					List<IPAddress> lBad = new List<IPAddress>();
					TricksterEngine.ParseDnsAnswers(new byte[] { 1, 2, 3 }, 3, lBad);
					lC = lC && lShort.Count == 0 && lBad.Count == 0;
					bool lSet = false;
					if (!Running)
					{
						TricksterEngine.SetLocalRelay(true);
						lSet = TricksterEngine.LocalRelayEnabled && !TricksterEngine.LocalRelayActive;
						TricksterEngine.SetLocalRelay(false);
						lSet = lSet && !TricksterEngine.LocalRelayEnabled && !TricksterEngine.LocalRelayActive;
					}
					else
					{
						lSet = true;
					}
					// 2.31.13: loopback/0.0.0.0 отбрасываются резолвером релея (защита от самоподключения)
					bool lIp = !TricksterEngine.RelayUsableIp(IPAddress.Loopback)
						&& !TricksterEngine.RelayUsableIp(IPAddress.Any)
						&& !TricksterEngine.RelayUsableIp(IPAddress.IPv6Loopback)
						&& !TricksterEngine.RelayUsableIp(null)
						&& TricksterEngine.RelayUsableIp(IPAddress.Parse("142.250.1.1"));
					// 2.31.13: входящий DNS-ответ несёт IfIdx/SubIfIdx исходного запроса (без них инъекция WinDivert не доходит до стека)
					byte[] lQAddr = new byte[80];
					lQAddr[8] = 0;
					lQAddr[10] = 0x02;
					lQAddr[16] = 0x11; lQAddr[17] = 0x22; lQAddr[18] = 0x33; lQAddr[19] = 0x44;
					lQAddr[20] = 0x05;
					byte[] lRAddr = TricksterEngine.LocalRelayDnsResponseAddr(lQAddr);
					bool lAddr = lRAddr != null && lRAddr.Length == 80
						&& lRAddr[8] == 0 && lRAddr[10] == (0x20 | 0x80)
						&& lRAddr[16] == 0x11 && lRAddr[17] == 0x22 && lRAddr[18] == 0x33 && lRAddr[19] == 0x44
						&& lRAddr[20] == 0x05
						&& lQAddr[10] == 0x02;
					// 2.31.14: IP-литерал резолвится и при включённом локальном релее (иначе пустой массив)
					IPAddress[] lLit4 = TricksterEngine.ResolveHostDirect("1.1.1.1", 300);
					IPAddress[] lLit6 = TricksterEngine.ResolveHostDirect("2606:4700:4700::1111", 300);
					bool lLit = lLit4 != null && lLit4.Length == 1 && lLit4[0].Equals(IPAddress.Parse("1.1.1.1"))
						&& lLit6 != null && lLit6.Length == 1 && lLit6[0].Equals(IPAddress.Parse("2606:4700:4700::1111"));
					// 2.31.13: снимок живых соединений и параллельные Add/Remove локального релея — под одним замком
					bool lLive = false;
					{
						RelayConn lConn = new RelayConn();
						lConn.Host = "live.example";
						lConn.Ip = "142.250.1.1";
						Exception lLiveErr = null;
						Thread lT = new Thread(new ThreadStart(delegate
						{
							try
							{
								for (int li = 0; li < 300; li++)
								{
									TricksterEngine.RelayLiveAdd(lConn);
									TricksterEngine.RelayLiveRemove(lConn);
								}
							}
							catch (Exception exLive)
							{
								lLiveErr = exLive;
							}
						}));
						lT.Start();
						try
						{
							for (int li = 0; li < 300; li++)
							{
								TricksterEngine.HotspotRelayLive();
							}
						}
						catch (Exception exLive2)
						{
							lLiveErr = exLive2;
						}
						lT.Join(5000);
						bool lClean;
						lock (TricksterEngine.RelayLiveLock)
						{
							lClean = !TricksterEngine.RelayLive.Contains(lConn);
						}
						lLive = lLiveErr == null && lClean;
					}
					// 2.31.13: метка порта резолвера снимается до закрытия сокета (порт можно занять сразу)
					bool lPort = false;
					UdpClient lUdp = new UdpClient(AddressFamily.InterNetwork);
					lUdp.Client.Bind(new IPEndPoint(IPAddress.Loopback, 0));
					int lPortNum = ((IPEndPoint)lUdp.Client.LocalEndPoint).Port;
					lock (TricksterEngine.LocalRelayResolveLock)
					{
						TricksterEngine.LocalRelayResolvePorts[lPortNum] = true;
					}
					// Порядок: в момент между снятием метки и закрытием сокета порт ещё занят старым сокетом.
					bool lMarkGoneAtHook = false;
					bool lStillOpenAtHook = false;
					TricksterEngine.LocalRelayResolveBeforeCloseForTest = delegate
					{
						lock (TricksterEngine.LocalRelayResolveLock)
						{
							lMarkGoneAtHook = !TricksterEngine.LocalRelayResolvePorts.ContainsKey(lPortNum);
						}
						UdpClient lProbe = null;
						try
						{
							lProbe = new UdpClient(AddressFamily.InterNetwork);
							lProbe.Client.Bind(new IPEndPoint(IPAddress.Loopback, lPortNum));
						}
						catch
						{
							lStillOpenAtHook = true;
						}
						finally
						{
							if (lProbe != null)
							{
								try
								{
									lProbe.Close();
								}
								catch
								{
								}
							}
						}
					};
					try
					{
						TricksterEngine.LocalRelayResolveDone(lUdp, lPortNum);
					}
					finally
					{
						TricksterEngine.LocalRelayResolveBeforeCloseForTest = null;
					}
					bool lMarkGone;
					lock (TricksterEngine.LocalRelayResolveLock)
					{
						lMarkGone = !TricksterEngine.LocalRelayResolvePorts.ContainsKey(lPortNum);
					}
					bool lClosed = false;
					UdpClient lAgain = null;
					try
					{
						lAgain = new UdpClient(AddressFamily.InterNetwork);
						lAgain.Client.Bind(new IPEndPoint(IPAddress.Loopback, lPortNum));
						lClosed = true;
					}
					catch
					{
					}
					finally
					{
						if (lAgain != null)
						{
							try
							{
								lAgain.Close();
							}
							catch
							{
							}
						}
					}
					lPort = lMarkGone && lMarkGoneAtHook && lStillOpenAtHook && lClosed;
					// 2.31.15: TCP-редирект локального релея — исходящий SYN на 443 переписывается на 127.0.0.1
					// (и src, и dst — рецепт WinDivert issue #82), ответ слушателя возвращает исходный IP и
					// локальный адрес приложения; свои сокеты и ответы не заворачиваются
					bool lRedir = false;
					{
						uint lOrig = TricksterEngine.LocalRelayIpToUint(IPAddress.Parse("142.250.1.1"));
						uint lLocal = TricksterEngine.LocalRelayIpToUint(IPAddress.Parse("192.168.0.50"));
						long lNow = DateTime.UtcNow.Ticks;
						byte[] lSyn = new byte[40];
						lSyn[0] = 0x45; lSyn[3] = 40; lSyn[9] = 6;
						lSyn[12] = 192; lSyn[13] = 168; lSyn[14] = 0; lSyn[15] = 50;
						lSyn[16] = 142; lSyn[17] = 250; lSyn[18] = 1; lSyn[19] = 1;
						lSyn[20] = (byte)(50000 >> 8); lSyn[21] = (byte)(50000 & 0xFF);
						lSyn[22] = 0x01; lSyn[23] = 0xBB;
						lSyn[33] = 0x02;
						byte[] lSynCopy = (byte[])lSyn.Clone();
						// свой сокет не заворачивается; чужой SYN на 443 — заворачивается, но исходный Loop не шлёт
						TricksterEngine.LocalRelayRedirectOn = true;
						TricksterEngine.LocalRelayOwnPortForTest = delegate(int port) { return port == 50000; };
						bool lOwnPort = !TricksterEngine.LocalRelayShouldDrop(lSynCopy);
						TricksterEngine.LocalRelayOwnPortForTest = null;
						bool lDrop = TricksterEngine.LocalRelayShouldDrop(lSynCopy)
							&& lSynCopy[16] == 142 && lSynCopy[17] == 250 && lSynCopy[18] == 1 && lSynCopy[19] == 1;
						bool lOut = TricksterEngine.LocalRelayRedirOutbound(lSyn, 40, lNow)
							&& lSyn[12] == 127 && lSyn[13] == 0 && lSyn[14] == 0 && lSyn[15] == 1
							&& lSyn[16] == 127 && lSyn[17] == 0 && lSyn[18] == 0 && lSyn[19] == 1
							&& lSyn[10] == 0 && lSyn[11] == 0 && lSyn[36] == 0 && lSyn[37] == 0;
						long lTok;
						uint lOrigGot;
						long lKey = TricksterEngine.LocalRelayTakeRedir(50000, out lTok, out lOrigGot);
						long lTokDummy; uint lOrigDummy;
						bool lMap = lKey != 0L && lTok != 0L && lOrigGot == lOrig
							&& TricksterEngine.LocalRelayRedirOrigByKey(lKey) == lOrig
							&& TricksterEngine.LocalRelayTakeRedir(50000, out lTokDummy, out lOrigDummy) == 0L
							&& TricksterEngine.LocalRelayTakeRedir(50001, out lTokDummy, out lOrigDummy) == 0L
							&& TricksterEngine.LocalRelayPeerAllowed(new IPEndPoint(IPAddress.Parse("192.168.0.50"), 50000))
							&& !TricksterEngine.LocalRelayPeerAllowed(new IPEndPoint(IPAddress.Parse("192.168.0.50"), 50001))
							&& TricksterEngine.LocalRelayPeerAllowed(new IPEndPoint(IPAddress.Loopback, 50001));
						byte[] lRep = new byte[40];
						lRep[0] = 0x45; lRep[3] = 40; lRep[9] = 6;
						lRep[12] = 127; lRep[13] = 0; lRep[14] = 0; lRep[15] = 1;
						lRep[16] = 127; lRep[17] = 0; lRep[18] = 0; lRep[19] = 1;
						lRep[20] = 0x01; lRep[21] = 0xBB;
						lRep[22] = (byte)(50000 >> 8); lRep[23] = (byte)(50000 & 0xFF);
						lRep[33] = 0x18;
						byte[] lRepCopy = (byte[])lRep.Clone();
						bool lRepOk = TricksterEngine.LocalRelayRedirReply(lRep, 40, lNow)
							&& lRep[12] == 142 && lRep[13] == 250 && lRep[14] == 1 && lRep[15] == 1
							&& lRep[16] == 192 && lRep[17] == 168 && lRep[18] == 0 && lRep[19] == 50
							&& lRep[10] == 0 && lRep[11] == 0 && lRep[36] == 0 && lRep[37] == 0;
						// не-SYN того же потока тоже заворачивается, не-443 и hotspot-назначение — нет
						byte[] lData = (byte[])lSynCopy.Clone();
						lData[33] = 0x18;
						bool lDataOk = TricksterEngine.LocalRelayShouldDrop(lData)
							&& TricksterEngine.LocalRelayRedirOutbound(lData, 40, lNow)
							&& lData[12] == 127 && lData[13] == 0 && lData[14] == 0 && lData[15] == 1
							&& lData[16] == 127 && lData[17] == 0 && lData[18] == 0 && lData[19] == 1;
						byte[] lPort80 = (byte[])lSynCopy.Clone();
						lPort80[23] = 80;
						byte[] lHot = (byte[])lSynCopy.Clone();
						lHot[12] = 192; lHot[13] = 168; lHot[14] = 137; lHot[15] = 243;
						bool lSkip = !TricksterEngine.LocalRelayShouldDrop(lPort80)
							&& !TricksterEngine.LocalRelayRedirOutbound(lPort80, 40, lNow)
							&& !TricksterEngine.LocalRelayShouldDrop(lHot)
							&& !TricksterEngine.LocalRelayRedirOutbound(lHot, 40, lNow);
						// 2.31.14: цель при включённом релее покрыта, не-цель — нет; DirectHttpsGet отвергает не-https
						bool lCover = !TricksterEngine.LocalRelayCoversHost("www.youtube.com");
						TricksterEngine.LocalRelayOn = true;
						bool lCover2 = TricksterEngine.LocalRelayCoversHost("www.youtube.com")
							&& !TricksterEngine.LocalRelayCoversHost("example.org");
						TricksterEngine.LocalRelayOn = false;
						int lSt; double lMs; string lErr;
						bool lHttpBad = !TricksterEngine.DirectHttpsGet("http://www.youtube.com/", 300, false, false, out lSt, out lMs, out lErr)
							&& lErr == "не https"
							&& !TricksterEngine.DirectHttpsGet("not a url", 300, false, false, out lSt, out lMs, out lErr);
						bool lReuse = TricksterEngine.DirectResponseReusable("HTTP/1.1 200 OK\r\nContent-Length: 5\r\n\r\n")
							&& !TricksterEngine.DirectResponseReusable("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n")
							&& !TricksterEngine.DirectResponseReusable(null);
						// 2.31.14: запись не истекает, пока по ней идёт трафик (10 мин > старых 120 с);
						// лимит 2048 соблюдается при активных записях (вытесняется самая старая);
						// аварийный выход потока редиректа снимает заворот и забывает хендл
						long lLater = lNow + TimeSpan.TicksPerMinute * 10;
						byte[] lDataLater = (byte[])lSynCopy.Clone();
						lDataLater[33] = 0x18;
						bool lOldAlive = TricksterEngine.LocalRelayShouldDrop(lDataLater)
							&& TricksterEngine.LocalRelayRedirOutbound(lDataLater, 40, lLater)
							&& lDataLater[12] == 127 && lDataLater[13] == 0 && lDataLater[14] == 0 && lDataLater[15] == 1
							&& lDataLater[16] == 127 && lDataLater[17] == 0 && lDataLater[18] == 0 && lDataLater[19] == 1;
						byte[] lRepLater = (byte[])lRepCopy.Clone();
						bool lRepLaterOk = TricksterEngine.LocalRelayRedirReply(lRepLater, 40, lLater + TimeSpan.TicksPerMinute * 10)
							&& lRepLater[12] == 142 && lRepLater[13] == 250 && lRepLater[14] == 1 && lRepLater[15] == 1
							&& lRepLater[16] == 192 && lRepLater[17] == 168 && lRepLater[18] == 0 && lRepLater[19] == 50;
						// 2.31.15: после конца обработки индекс порта снимается — повторный accept тот же порт не получит
						TricksterEngine.LocalRelayReleaseRedir(lKey, lTok);
						bool lRelOk = TricksterEngine.LocalRelayTakeRedir(50000, out lTokDummy, out lOrigDummy) == 0L;
						// 2.31.15: поколения записей и конфликт портов (находки ревью staging182)
						long lGenNow = lLater + TimeSpan.TicksPerMinute * 2;
						byte[] lSyn2 = (byte[])lSynCopy.Clone();
						lSyn2[16] = 142; lSyn2[17] = 250; lSyn2[18] = 2; lSyn2[19] = 2;
						bool lGenSyn = TricksterEngine.LocalRelayRedirOutbound(lSyn2, 40, lGenNow)
							&& lSyn2[12] == 127 && lSyn2[13] == 0 && lSyn2[14] == 0 && lSyn2[15] == 1
							&& lSyn2[16] == 127 && lSyn2[17] == 0 && lSyn2[18] == 0 && lSyn2[19] == 1;
						long lTok2; uint lOrig2;
						long lKey2 = TricksterEngine.LocalRelayTakeRedir(50000, out lTok2, out lOrig2);
						bool lGenNew = lKey2 == lKey && lTok2 != lTok && lOrig2 == 0x8EFA0202u;
						// старый finally (токен прошлого поколения) не снимает индекс нового соединения
						TricksterEngine.LocalRelayReleaseRedir(lKey, lTok);
						byte[] lRep2 = (byte[])lRepCopy.Clone();
						bool lGenKeep = TricksterEngine.LocalRelayRedirReply(lRep2, 40, lGenNow)
							&& lRep2[12] == 142 && lRep2[13] == 250 && lRep2[14] == 2 && lRep2[15] == 2;
						TricksterEngine.LocalRelayReleaseRedir(lKey, lTok2);
						bool lGenGone = TricksterEngine.LocalRelayTakeRedir(50000, out lTokDummy, out lOrigDummy) == 0L;
						// один порт на двух локальных адресах: второй SYN не заворачивается, пока жив первый
						byte[] lSynA = (byte[])lSynCopy.Clone();
						lSynA[12] = 192; lSynA[13] = 168; lSynA[14] = 0; lSynA[15] = 51;
						lSynA[16] = 142; lSynA[17] = 250; lSynA[18] = 3; lSynA[19] = 3;
						lSynA[20] = (byte)(50010 >> 8); lSynA[21] = (byte)(50010 & 0xFF);
						long lTokA = 0L; uint lOrigA = 0u;
						bool lDupA = TricksterEngine.LocalRelayRedirOutbound(lSynA, 40, lGenNow);
						if (lDupA) lDupA = TricksterEngine.LocalRelayTakeRedir(50010, out lTokA, out lOrigA) != 0L && lOrigA == 0x8EFA0303u;
						byte[] lSynB = (byte[])lSynCopy.Clone();
						lSynB[16] = 142; lSynB[17] = 250; lSynB[18] = 4; lSynB[19] = 4;
						lSynB[20] = (byte)(50010 >> 8); lSynB[21] = (byte)(50010 & 0xFF);
						bool lDupB = !TricksterEngine.LocalRelayRedirOutbound(lSynB, 40, lGenNow)
							&& lSynB[12] == 192 && lSynB[13] == 168 && lSynB[14] == 0 && lSynB[15] == 50
							&& lSynB[16] == 142 && lSynB[17] == 250 && lSynB[18] == 4 && lSynB[19] == 4;
						byte[] lRepA = (byte[])lRepCopy.Clone();
						lRepA[22] = (byte)(50010 >> 8); lRepA[23] = (byte)(50010 & 0xFF);
						bool lDupRep = TricksterEngine.LocalRelayRedirReply(lRepA, 40, lGenNow)
							&& lRepA[12] == 142 && lRepA[13] == 250 && lRepA[14] == 3 && lRepA[15] == 3
							&& lRepA[16] == 192 && lRepA[17] == 168 && lRepA[18] == 0 && lRepA[19] == 51;
						long lKeyA = ((long)TricksterEngine.LocalRelayIpToUint(IPAddress.Parse("192.168.0.51")) << 16) | 50010L;
						TricksterEngine.LocalRelayReleaseRedir(lKeyA, lTokA);
						bool lDupFree = TricksterEngine.LocalRelayRedirOutbound(lSynB, 40, lGenNow)
							&& lSynB[16] == 127 && lSynB[17] == 0 && lSynB[18] == 0 && lSynB[19] == 1;
						long lTokB; uint lOrigB;
						long lKeyB = TricksterEngine.LocalRelayTakeRedir(50010, out lTokB, out lOrigB);
						bool lDupOk = lDupA && lDupB && lDupRep && lDupFree && lKeyB != 0L && lOrigB == 0x8EFA0404u;
						TricksterEngine.LocalRelayReleaseRedir(lKeyB, lTokB);
						// 2.31.16: интерфейс исходного SYN сохраняется в записи и возвращается для inbound-инъекции ответа;
						// LAN/служебные адреса назначения не заворачиваются и не вырезаются из основного Loop.
						byte[] lNicAddr = new byte[80];
						lNicAddr[10] = 0x02; lNicAddr[16] = 11; lNicAddr[20] = 3;
						byte[] lSynIf = (byte[])lSynCopy.Clone();
						lSynIf[20] = (byte)(50030 >> 8); lSynIf[21] = (byte)(50030 & 0xFF);
						bool lIfOut = TricksterEngine.LocalRelayRedirOutbound(lSynIf, 40, lGenNow, lNicAddr);
						long lTokIf; uint lOrigIf;
						long lKeyIf = TricksterEngine.LocalRelayTakeRedir(50030, out lTokIf, out lOrigIf);
						byte[] lRepIf = (byte[])lRepCopy.Clone();
						lRepIf[22] = (byte)(50030 >> 8); lRepIf[23] = (byte)(50030 & 0xFF);
						uint lGotIf, lGotSub;
						bool lIfRep = lKeyIf != 0L && TricksterEngine.LocalRelayRedirReply(lRepIf, 40, lGenNow, out lGotIf, out lGotSub)
							&& lGotIf == 11u && lGotSub == 3u;
						TricksterEngine.LocalRelayReleaseRedir(lKeyIf, lTokIf);
						byte[] lLan = (byte[])lSynCopy.Clone();
						lLan[16] = 192; lLan[17] = 168; lLan[18] = 0; lLan[19] = 1;
						byte[] lPriv = (byte[])lSynCopy.Clone();
						lPriv[16] = 10; lPriv[17] = 1; lPriv[18] = 2; lPriv[19] = 3;
						bool lPrivSkip = !TricksterEngine.LocalRelayShouldDrop(lLan) && !TricksterEngine.LocalRelayRedirOutbound(lLan, 40, lGenNow)
							&& !TricksterEngine.LocalRelayShouldDrop(lPriv) && !TricksterEngine.LocalRelayRedirOutbound(lPriv, 40, lGenNow);
						// 2.31.17: повтор SYN с другим интерфейсом обновляет IfIdx/SubIfIdx записи (NIT DeepSeek)
						byte[] lNic2 = new byte[80];
						lNic2[10] = 0x02; lNic2[16] = 12; lNic2[20] = 4;
						byte[] lSynIfR = (byte[])lSynCopy.Clone();
						lSynIfR[20] = (byte)(50031 >> 8); lSynIfR[21] = (byte)(50031 & 0xFF);
						byte[] lSynIfR2 = (byte[])lSynIfR.Clone();
						bool lIfUpdOut = TricksterEngine.LocalRelayRedirOutbound(lSynIfR, 40, lGenNow + TimeSpan.TicksPerSecond, lNicAddr)
							&& TricksterEngine.LocalRelayRedirOutbound(lSynIfR2, 40, lGenNow + TimeSpan.TicksPerSecond * 2, lNic2);
						byte[] lRepIf2 = (byte[])lRepCopy.Clone();
						lRepIf2[22] = (byte)(50031 >> 8); lRepIf2[23] = (byte)(50031 & 0xFF);
						uint lGotIf2, lGotSub2;
						bool lIfUpd = lIfUpdOut && TricksterEngine.LocalRelayRedirReply(lRepIf2, 40, lGenNow + TimeSpan.TicksPerSecond * 2, out lGotIf2, out lGotSub2)
							&& lGotIf2 == 12u && lGotSub2 == 4u;
						// 2.31.17: итоговые байты WINDIVERT_ADDRESS запроса и ответа (NIT DeepSeek)
						byte[] lAddrReq = new byte[80];
						TricksterEngine.LocalRelayPrepareRedirAddr(lAddrReq);
						byte[] lAddrRep = TricksterEngine.LocalRelayBuildReplyAddr(11u, 3u);
						bool lAddrBytes = lAddrReq[10] == 0x66 && lAddrReq[16] == 1 && lAddrReq[17] == 0 && lAddrReq[18] == 0 && lAddrReq[19] == 0
							&& lAddrReq[20] == 0 && lAddrReq[21] == 0 && lAddrReq[22] == 0 && lAddrReq[23] == 0
							&& lAddrRep[8] == 0 && lAddrRep[10] == 0x60 && lAddrRep[16] == 11 && lAddrRep[17] == 0 && lAddrRep[18] == 0 && lAddrRep[19] == 0
							&& lAddrRep[20] == 3 && lAddrRep[21] == 0 && lAddrRep[22] == 0 && lAddrRep[23] == 0;
						bool lIfMetaOk = lIfOut && lIfRep && lPrivSkip && lIfUpd && lAddrBytes;
						// TTL: истёкшая запись не заворачивает трафик и не переписывает ответ даже при малом числе записей
						long lPast = lNow - TimeSpan.TicksPerMinute * 40;
						byte[] lTtlSyn = (byte[])lSynCopy.Clone();
						lTtlSyn[20] = (byte)(50020 >> 8); lTtlSyn[21] = (byte)(50020 & 0xFF);
						long lTtlKey = ((long)lLocal << 16) | 50020L;
						bool lTtlCreated = TricksterEngine.LocalRelayRedirOutbound(lTtlSyn, 40, lPast);
						byte[] lTtlData = (byte[])lSynCopy.Clone();
						lTtlData[20] = (byte)(50020 >> 8); lTtlData[21] = (byte)(50020 & 0xFF);
						lTtlData[33] = 0x18;
						bool lTtlExp = lTtlCreated
							&& !TricksterEngine.LocalRelayShouldDrop(lTtlData)
							&& !TricksterEngine.LocalRelayRedirOutbound(lTtlData, 40, DateTime.UtcNow.Ticks)
							&& TricksterEngine.LocalRelayRedirOrigByKey(lTtlKey) == 0u;
						byte[] lTtlSyn2 = (byte[])lSynCopy.Clone();
						lTtlSyn2[20] = (byte)(50021 >> 8); lTtlSyn2[21] = (byte)(50021 & 0xFF);
						bool lTtlCreated2 = TricksterEngine.LocalRelayRedirOutbound(lTtlSyn2, 40, lPast);
						byte[] lTtlRep = (byte[])lRepCopy.Clone();
						lTtlRep[22] = (byte)(50021 >> 8); lTtlRep[23] = (byte)(50021 & 0xFF);
						bool lTtlRepOk = lTtlCreated2
							&& !TricksterEngine.LocalRelayRedirReply(lTtlRep, 40, DateTime.UtcNow.Ticks)
							&& lTtlRep[12] == 127 && lTtlRep[16] == 127;
						// 2.31.19: активная (Claimed) запись не истекает лениво: ShouldDrop/RedirOutbound/RedirReply при LastTicks старше TTL
						byte[] lClSyn = (byte[])lSynCopy.Clone();
						lClSyn[20] = (byte)(50022 >> 8); lClSyn[21] = (byte)(50022 & 0xFF);
						bool lClCreated = TricksterEngine.LocalRelayRedirOutbound(lClSyn, 40, lNow);
						long lClTok = 0L; uint lClOrig = 0u;
						long lClKey = TricksterEngine.LocalRelayTakeRedir(50022, out lClTok, out lClOrig);
						byte[] lClOld = (byte[])lSynCopy.Clone();
						lClOld[20] = (byte)(50022 >> 8); lClOld[21] = (byte)(50022 & 0xFF);
						lClOld[33] = 0x18;
						// состариваем запись: не-SYN пакет с временем lPast (40 мин назад) обновляет LastTicks на lPast
						bool lClAged = TricksterEngine.LocalRelayRedirOutbound(lClOld, 40, lPast);
						byte[] lClData = (byte[])lSynCopy.Clone();
						lClData[20] = (byte)(50022 >> 8); lClData[21] = (byte)(50022 & 0xFF);
						lClData[33] = 0x18;
						bool lClKeep = lClCreated && lClAged && lClKey != 0L && lClOrig == 0x8EFA0101u
							&& TricksterEngine.LocalRelayShouldDrop(lClData) && TricksterEngine.LocalRelayRedirOutbound(lClData, 40, lNow)
							&& lClData[12] == 127 && lClData[16] == 127;
						byte[] lClRep = (byte[])lRepCopy.Clone();
						lClRep[22] = (byte)(50022 >> 8); lClRep[23] = (byte)(50022 & 0xFF);
						bool lClRepOk = lClKeep && TricksterEngine.LocalRelayRedirReply(lClRep, 40, lNow)
							&& lClRep[12] == 142 && lClRep[13] == 250 && lClRep[14] == 1 && lClRep[15] == 1;
						TricksterEngine.LocalRelayReleaseRedir(lClKey, lClTok);
						// после Release запись снова неактивна: индекс снят, а запись удаляется по TTL
						bool lClReleased = TricksterEngine.LocalRelayTakeRedir(50022, out lClTok, out lClOrig) == 0L;
						byte[] lClAfter = (byte[])lSynCopy.Clone();
						lClAfter[20] = (byte)(50022 >> 8); lClAfter[21] = (byte)(50022 & 0xFF);
						lClAfter[33] = 0x18;
						bool lClAged2 = TricksterEngine.LocalRelayRedirOutbound(lClAfter, 40, lPast);
						bool lClGone = lClAged2 && !TricksterEngine.LocalRelayShouldDrop(lClAfter) && TricksterEngine.LocalRelayRedirOrigByKey(lClKey) == 0u;
						bool lGenOk = lGenSyn && lGenNew && lGenKeep && lGenGone && lDupOk && lTtlExp && lTtlRepOk && lClKeep && lClRepOk && lClReleased && lClGone;
						byte[] lFill = (byte[])lSynCopy.Clone();
						for (int lf = 0; lf < 2049; lf++)
						{
							int lfp = 51000 + lf;
							lFill[12] = 192; lFill[13] = 168; lFill[14] = 0; lFill[15] = 50;
							lFill[16] = 142; lFill[17] = 250; lFill[18] = 1; lFill[19] = 1;
							lFill[20] = (byte)(lfp >> 8); lFill[21] = (byte)(lfp & 0xFF);
							lFill[33] = 0x02;
							TricksterEngine.LocalRelayRedirOutbound(lFill, 40, lLater + lf);
						}
						byte[] lEvicted = (byte[])lSynCopy.Clone();
						lEvicted[20] = (byte)(51000 >> 8); lEvicted[21] = (byte)(51000 & 0xFF);
						lEvicted[33] = 0x18;
						byte[] lKept = (byte[])lSynCopy.Clone();
						lKept[20] = (byte)(53048 >> 8); lKept[21] = (byte)(53048 & 0xFF);
						lKept[33] = 0x18;
						bool lLimitOk = !TricksterEngine.LocalRelayRedirOutbound(lEvicted, 40, lLater + 5000)
							&& TricksterEngine.LocalRelayRedirOutbound(lKept, 40, lLater + 5000);
						TricksterEngine.LocalRelayRedirectOn = true;
						TricksterEngine.LocalRelayOn = true;
						TricksterEngine.LocalRelayRedirHandleForTest = new IntPtr(12345);
						TricksterEngine.LocalRelayRedirInHandleForTest = new IntPtr(12346);
						TricksterEngine.LocalRelayDnsHandleForTest = new IntPtr(12347);
						System.Collections.Generic.List<IntPtr> lShut = new System.Collections.Generic.List<IntPtr>();
						TricksterEngine.LocalRelayShutdownForTest = delegate(IntPtr h) { lShut.Add(h); };
						try
						{
							TricksterEngine.ReleaseLocalRelayRedirHandle(new IntPtr(12345));
						}
						finally
						{
							TricksterEngine.LocalRelayShutdownForTest = null;
						}
						bool lRedirGone = !TricksterEngine.LocalRelayRedirectOn && !TricksterEngine.LocalRelayOn
							&& TricksterEngine.LocalRelayRedirHandleForTest == IntPtr.Zero
							&& TricksterEngine.LocalRelayRedirInHandleForTest == new IntPtr(12346)
							&& TricksterEngine.LocalRelayDnsHandleForTest == new IntPtr(12347)
							&& lShut.Count == 2 && lShut.Contains(new IntPtr(12346)) && lShut.Contains(new IntPtr(12347));
						TricksterEngine.LocalRelayRedirInHandleForTest = IntPtr.Zero;
						TricksterEngine.LocalRelayDnsHandleForTest = IntPtr.Zero;
						lRedir = lOwnPort && lDrop && lOut && lMap && lRepOk && lDataOk && lSkip && lCover && lCover2 && lHttpBad && lReuse && lOldAlive && lRepLaterOk && lRelOk && lGenOk && lLimitOk && lIfMetaOk && lRedirGone;
					}
				smLocal = lA && lB && lC && lSet && lIp && lAddr && lLit && lLive && lPort && lRedir;
					localWhy = " a=" + lA + " b=" + lB + " c=" + lC + " set=" + lSet + " ip=" + lIp + " addr=" + lAddr + " lit=" + lLit + " live=" + lLive + " port=" + lPort + "(" + lMarkGone + "," + lMarkGoneAtHook + "," + lStillOpenAtHook + "," + lClosed + ") redir=" + lRedir;
				}
				catch (Exception exLocal)
				{
					localWhy = " ex=" + exLocal.GetType().Name;
				}
				finally
				{
					_targets = lTargetsOld;
					TricksterEngine.LocalRelayOwnPortForTest = null;
					TricksterEngine.LocalRelayRedirHandleForTest = IntPtr.Zero;
					TricksterEngine.LocalRelayRedirInHandleForTest = IntPtr.Zero;
					TricksterEngine.LocalRelayDnsHandleForTest = IntPtr.Zero;
					TricksterEngine.LocalRelayShutdownForTest = null;
					TricksterEngine.LocalRelayRedirectOn = false;
					TricksterEngine.LocalRelayOn = false;
					if (!Running)
					{
						TricksterEngine.SetLocalRelay(false);
					}
				}
			}
			bool smAck = smAckStall && smAckOnce && smAckNo && smAckPart && smAckTtfb && smAckVoice && smAckOff && smAckHandled && smAckFail && smAckStale && smAckTrickOk && smAckUnavail && smAckRetr && smAckPend && smAckPendStale && smAckTtfbNet && smAckData && smAckOld && smAckStaleAck && smAckProbe && smAckClean && smAckHttp && smAckTryHttp;
			smOk = smFirst && smVolume && smLength && smLength2 && smFin && smFinShort && smSmallCL && smRetrans && smRetransOk && smKeep && smKeepOk && smPartial && smStall && smZeroOne && smZeroDiff && smSameSeqLen && smOneSeg && smNoRetrans && smStallCount && smTls && smTlsStall && smTlsAfter && smOoo && smOverlap && smHdr && smHdr2 && smHdr3 && smHdr4 && smReuse && smPostHs && smWrap && smTlsReuse && smFailover && smDedupe && smMismatch && smMismatchThen && smStaleOk && smStaleThen && smRelease && smVoice && smRelayQuiet && smOff && smOwnSet && smOwnHost && smOwnFailed && smOwn2Set && smForeignHost && smForeign && smOwnStale && smRecentOk && smConfirmOff && smProbe && smProbeEx && smCalib && smChainBefore && smChainCleared && smTcpSeq && smAck && smBurst && smMet && smDiag && smPorts && smRace && smLocal;
					if (!smOk)
					{
				smErr = "first=" + smFirst + " volume=" + smVolume + " length=" + smLength + "/" + smLength2 + " fin=" + smFin + "/" + smFinShort + " smallCL=" + smSmallCL + " retrans=" + smRetrans + "/" + smRetransOk + " keep=" + smKeep + "/" + smKeepOk + " partial=" + smPartial + " stall=" + smStall + " zeroOne=" + smZeroOne + " zeroDiff=" + smZeroDiff + " sameSeqLen=" + smSameSeqLen + " oneSeg=" + smOneSeg + " noRetr=" + smNoRetrans + " stallCount=" + smStallCount + " tls=" + smTls + "/" + smTlsStall + "/" + smTlsAfter + " ooo=" + smOoo + "/" + smOverlap + " hdr=" + smHdr + "/" + smHdr2 + "/" + smHdr3 + "/" + smHdr4 + " reuse=" + smReuse + " postHs=" + smPostHs + " wrap=" + smWrap + " tlsReuse=" + smTlsReuse + " after=" + smAfter + " dedupe=" + smDedupe + " mismatch=" + smMismatch + "/" + smMismatchThen + " stale=" + smStaleOk + "/" + smStaleThen + " release=" + smRelease + " voice=" + smVoice + " off=" + smOff + " own=" + smOwnSet + "/" + smOwnHost + "/" + smOwnFailed + " foreign=" + smOwn2Set + "/" + smForeignHost + "/" + smForeign + " ownStale=" + smOwnStale + " recentOk=" + smRecentOk + " confirmOff=" + smConfirmOff + " probe=" + smProbe + "/" + smProbeEx + " calib=" + smCalib + " chain=" + smChainCleared + "/" + smChainBefore + " seq=" + smTcpSeq + " ack=" + smAckStall + "/" + smAckOnce + "/" + smAckNo + "/" + smAckPart + "/" + smAckTtfb + "/" + smAckVoice + "/" + smAckOff + "/" + smAckHandled + "/" + smAckFail + "/" + smAckStale + "/" + smAckTrickOk + "/" + smAckUnavail + "/" + smAckRetr + "/" + smAckPend + "/" + smAckPendStale + "/" + smAckTtfbNet + "/" + smAckData + "/" + smAckOld + "/" + smAckStaleAck + "/" + smAckProbe + "/" + smAckClean + "/" + smAckHttp + "/" + smAckTryHttp + " burst=" + smBurst + " metrics=" + smMet + metWhy + " diag=" + smDiag + diagWhy + " ports=" + smPorts + " race=" + smRace + smRaceWhy + " local=" + smLocal + localWhy;
					}
				}
				catch (Exception exSm)
				{
					smErr = exSm.Message;
				}
				finally
				{
					lock (Sync)
					{
						StreamReset();
						HandledHosts.Clear();
						HandledAt.Clear();
						HandledTrick.Clear();
					}
					StreamConfirmOn = true;
					AckWatchOn = true;
					AckWatchAvailable = false;
					SetNetForTest(smNetBefore);
					ResetWaveForTest();
					try
					{
						if (Directory.Exists(smDir))
						{
							foreach (string smFile in Directory.GetFiles(smDir)) File.Delete(smFile);
						}
						StrategyState.Load();
					}
					catch
					{
					}
					CustomStrategies.DirOverride = smDirBefore;
					StoreDirOverride = smDirBefore;
					try
					{
						Directory.Delete(smDir, true);
					}
					catch
					{
					}
				}
				if (!smOk)
				{
					num++;
					stringBuilder.AppendLine("FAIL поток: " + smErr);
				}
				else
				{
					stringBuilder.AppendLine("ok   поток: успех приёма — по объёму, Content-Length (свой заголовок и своя длина у каждого ответа keep-alive, тело после заголовков, короткий ответ с FIN) или FIN с данными; ретрансмиссии сервера байты не добавляют; TLS-рукопожатие не в счёт до Finished, признак TLS живёт на соединении; вставший поток (окно 3 с, тишина 1.5 с, от 2 ретрансмиссий сегмента клиента; upload и новые сегменты — не stall) — отказ и смена приёма; ACK-детектор (этап 4): сервер не подтверждает данные дольше порога (EWMA TTFB × 3, 1.5–4 с, по умолчанию 2 с) — одно событие на эпизод, частичный ACK перезапускает отсчёт, голос/проба/выключенный AckWatch не наблюдаются, новый MarkDone и StreamReset чистят учёт; голос и «без обхода» не трогаются; своя на своём хосте — отказ в сети, на чужом — только отметка хоста; недавний успех хоста защищает от устаревшего stall; выключатель на ходу сбрасывает потоки; проба фона и калибровка в статистику не идут; повторный stall того же хоста и событие от прежнего приёма (в т.ч. приём сменили между событием и применением) приём не двигают и отказ не пишут; массовые затыки (3 разных хоста за 10 с) не меняют приёмы и не копят волну; пассивный рейтинг приёмов (2.31.10): EWMA TTFB, затухание 72 ч, кандидаты по рейтингу, сохранение и чтение старого файла без [metrics]");
				}
			}
			catch (Exception exStream)
			{
				num++;
				stringBuilder.AppendLine("FAIL поток: " + exStream.Message);
			}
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
						lock (StrategyState.Gate)
						{
							StrategyState.FakeFailAt[famEdge] = DateTime.Now.AddMinutes(-11.0);
						}
						Failover(famEdge);
						int famFirst = GetHostTrick(famEdge);
						bool famTried = false;
						lock (StrategyState.Gate)
						{
							StrategyState.FailChainState famChain;
							if (StrategyState.FailChain.TryGetValue(famEdge, out famChain)) famTried = famChain.Tried.Contains(famSameId);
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
						lock (StrategyState.Gate)
						{
							StrategyState.FakeFailAt["pref4.example"] = DateTime.Now.AddMinutes(-11.0);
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
						// делаем запись состояния невозможной: на месте файла состояния — каталог
						string pref8Tried = Path.Combine(prefDir, StrategyState.StateFileName);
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
							stringBuilder.AppendLine("FAIL фон: сбой записи состояния при подтверждении (" + pref8Id + ", " + pref8Marked + ", " + pref8ClearFailed + ", " + pref8Kept + ", " + pref8ConfirmFails + ", " + pref8Confirmed + ")");
						}
						else
						{
							stringBuilder.AppendLine("ok   фон: сбой записи состояния при снятии отметок — откат, подтверждение не засчитано");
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
					// волна блокировок считается только по выученным приёмам: отказы дефолтного hostfakesplit на новых хостах
					// (в том числе сразу после сброса выученного) волну не поднимают — иначе сброс сам себя воспроизводит
					ResetWaveForTest();
					CommitLearnForTest("est-1.example", 5, localNet4);
					CommitLearnForTest("est-2.example", 5, localNet4);
					CommitLearnForTest("est-3.example", 5, localNet4);
					Failover("fresh-1.example");
					Failover("fresh-2.example");
					Failover("fresh-3.example");
					bool waveFreshQuiet = !InWave;
					Failover("est-1.example");
					Failover("est-2.example");
					Failover("est-3.example");
					bool waveEstablished = InWave;
					ResetWaveForTest();
					// хост выучен в другой сети: после смены сети действует дефолт, его отказ волну не поднимает
					// (MINOR DeepSeek 29.12.2026: NetHostKnown раньше не учитывался в IsEstablishedTrick)
					CommitLearnForTest("othernet-1.example", 0, localNet4);
					CommitLearnForTest("othernet-2.example", 0, localNet4);
					CommitLearnForTest("othernet-3.example", 0, localNet4);
					SetNetForTest("net-other");
					Failover("othernet-1.example");
					Failover("othernet-2.example");
					Failover("othernet-3.example");
					bool waveOtherNetQuiet = !InWave;
					SetNetForTest(localNet4);
					ResetWaveForTest();
					if (!waveOtherNetQuiet)
					{
						num++;
						stringBuilder.AppendLine("FAIL фон: отказ дефолтного приёма после смены сети поднял волну");
					}
					else
					{
						stringBuilder.AppendLine("ok   фон: после смены сети дефолтный отказ хоста с записями других сетей волну не поднимает");
					}
					if (!waveFreshQuiet || !waveEstablished)
					{
						num++;
						stringBuilder.AppendLine("FAIL фон: волна по выученным приёмам (свежие=" + waveFreshQuiet + ", выученные=" + waveEstablished + ")");
					}
					else
					{
						stringBuilder.AppendLine("ok   фон: волна считается по выученным приёмам, отказы дефолтного hostfakesplit её не поднимают");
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
				bool flag148 = StrategyState.TrickByHost.TryGetValue("voice.learn.discord.media", out value) && value == 3;
				Failover("x.discord.media");
				bool flag149 = !StrategyState.TrickByHost.ContainsKey("x.discord.media");
				ForcedVoiceTrick = -1;
				Failover("x.discord.media");
				bool flag150 = !StrategyState.TrickByHost.ContainsKey("x.discord.media");
				bool flag151 = !StrategyState.TrickByNetHost.ContainsKey(NetHostKey(LocalNet, "x.discord.media"));
				bool flag152 = !SetHostTrick("x.discord.media", 3, LocalNet);
				string statePath = Path.Combine(StoreDirOverride, StrategyState.StateFileName);
				if (File.Exists(statePath)) File.Delete(statePath);
				File.WriteAllLines(Path.Combine(StoreDirOverride, "engine-tricks.txt"), new string[2]
				{
					"host|x.discord.media|2|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
					"host|keep.example|4|" + DateTime.Now.ToString("yyyy-MM-dd HH:mm")
				});
				LoadTricks();
				bool flag153 = !StrategyState.TrickByHost.ContainsKey("x.discord.media") && StrategyState.TrickByHost.ContainsKey("keep.example");
				StrategyState.TrickByHost.Remove("keep.example");
				StrategyState.TrickStamp.Remove("host|keep.example");
				if (File.Exists(statePath)) File.Delete(statePath);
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
				bool discordMigratedOk = !StrategyState.TrickByHost.ContainsKey("discord.com") && !StrategyState.TrickByHost.ContainsKey("discord.gg") && StrategyState.TrickByHost.ContainsKey("cdn.discordapp.com") && StrategyState.TrickByHost["cdn.discordapp.com"] == 0 && StrategyState.TrickByHost.ContainsKey("keep.example") && StrategyState.TrickByHost["keep.example"] == 3 && !StrategyState.TrickByNetHost.ContainsKey(NetHostKey(LocalNet, "discord.com")) && !StrategyState.TrickByHost.ContainsKey("discordapp.com") && !StrategyState.TrickByNetHost.ContainsKey(NetHostKey(LocalNet, "discordapp.net")) && StrategyState.TrickByNet.ContainsKey("142.250.0.0/24") && StrategyState.TrickByNet["142.250.0.0/24"] == 3;
				bool discordEpochOk = migratedText.IndexOf("# epoch: 3", StringComparison.Ordinal) >= 0 && migratedText.IndexOf("host|discord.com|4", StringComparison.Ordinal) < 0 && migratedText.IndexOf("host|discord.gg|3", StringComparison.Ordinal) < 0 && migratedText.IndexOf("net-host|v2:voice-test-net|discord.com", StringComparison.Ordinal) < 0 && migratedText.IndexOf("host|discordapp.com|4", StringComparison.Ordinal) < 0 && migratedText.IndexOf("net-host|v2:voice-test-net|discordapp.net", StringComparison.Ordinal) < 0;
				string[] snapDefault = TrickSnapshot();
				string[] snapFull = TrickSnapshot(true);
				bool snapDefaultHidesHfs = Array.IndexOf(snapDefault, "приём: cdn.discordapp.com → hostfakesplit") < 0;
				bool snapFullShowsHfs = Array.IndexOf(snapFull, "приём: cdn.discordapp.com → hostfakesplit") >= 0;
				bool snapFullKeepsNet = Array.IndexOf(snapFull, "подсеть: 142.250.0.0/24 → fake+multisplit+seqovl") >= 0;
				StrategyState.TrickByHost.Remove("cdn.discordapp.com");
				StrategyState.TrickByHost.Remove("keep.example");
				StrategyState.TrickStamp.Remove("host|cdn.discordapp.com");
				StrategyState.TrickStamp.Remove("host|keep.example");
				StrategyState.TrickByNet.Remove("142.250.0.0/24");
				StrategyState.TrickStamp.Remove("net|142.250.0.0/24");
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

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

		private struct VoiceFlowKey
		{
			public uint Src;

			public uint Dst;

			public int Sport;

			public int Dport;
		}

		private const string VoiceFilter = "outbound and (udp.DstPort >= 19294 and udp.DstPort <= 19344 or udp.DstPort >= 50000 and udp.DstPort <= 50100 or udp.DstPort == 3478 or udp.DstPort == 5349 or udp.DstPort == 443 or (udp.DstPort >= 19302 and udp.DstPort <= 19309)) and not loopback";

		private const int VoiceRepeats = 6;

							/// <summary>QUIC-приманка к IP Discovery/STUN (как quic_google2 в zapret 2.0.0).</summary>
							public static bool VoiceQuicDecoy = false;

		private const int VoiceFakeTtl = 4;

		private const int VoiceFlowLimit = 4;

		private static IntPtr _voiceHandle = IntPtr.Zero;

		private static Thread _voiceThread;

		private static int _voiceGen;

		private static byte[] _voiceTemplate;

		private static long _voiceFakes;

		private static long _voiceIn;

	private static readonly long[] _vkind = new long[7];



		internal const string VoicePortFilter = "outbound and (udp.DstPort >= 19294 and udp.DstPort <= 19344 or udp.DstPort >= 50000 and udp.DstPort <= 50100 or udp.DstPort == 3478 or udp.DstPort == 5349 or udp.DstPort == 443 or (udp.DstPort >= 19302 and udp.DstPort <= 19309)) and not loopback";

		internal static bool VoiceFakeSetting = false;

		internal static int ForcedVoiceTrick = -1;

		private static readonly Dictionary<VoiceFlowKey, int> VoiceFlowCount = new Dictionary<VoiceFlowKey, int>();

		private static readonly object VoiceFlowLock = new object();

		public static int VoiceFakeCount
		{
			get
			{
				return (int)Interlocked.Read(ref _voiceFakes);
			}
		}

		public static int VoiceInCount
		{
			get
			{
				return (int)Interlocked.Read(ref _voiceIn);
			}
		}

		private static bool IsVoiceHost(string h)
		{
			if (h == null)
			{
				return false;
			}
			if (h.Equals("gateway.discord.gg", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			if (h.Equals("discord.media", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			return h.EndsWith(".discord.media", StringComparison.OrdinalIgnoreCase);
		}

		internal static bool IsVoiceMediaHost(string h)
		{
			if (h == null)
			{
				return false;
			}
			if (h.Equals("discord.media", StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
			return h.EndsWith(".discord.media", StringComparison.OrdinalIgnoreCase);
		}

		internal static int NormalizeForcedVoiceTrick(int raw)
		{
			switch (raw)
			{
			case 0:
				return 2;
			case 1:
			case 2:
			case 3:
			case 4:
			case 5:
			case 6:
				return raw;
			default:
				return -1;
			}
		}

		internal static int ExternalForcedVoiceTrick()
		{
			if (ForcedVoiceTrick != 2)
			{
				return ForcedVoiceTrick;
			}
			return 0;
		}

		private static bool VoiceForcedValue(out int trick)
		{
			trick = ForcedVoiceTrick;
			if (trick != 2 && trick != 1 && trick != 3 && trick != 4 && trick != 5)
			{
				return trick == 6;
			}
			return true;
		}

		private static bool IsDiscordIpDiscovery(byte[] p, int at, int len)
		{
			if (len != 74 || at + 74 > p.Length)
			{
				return false;
			}
			if (p[at] != 0 || p[at + 1] != 1 || p[at + 2] != 0 || p[at + 3] != 70)
			{
				return false;
			}
			// Байты 72-73 — порт (PTB шлёт там 0x5F64), они не обязаны быть нулевыми.
			for (int i = 8; i < 72; i++)
			{
				if (p[at + i] != 0)
				{
					return false;
				}
			}
			return true;
		}

		/// <summary>Сколько подделок ещё можно отправить в поток (считаем пакеты, а не серии).</summary>
		private static int VoiceFlowAllows(byte[] packet, int ipHdr, int want, int bucket)
		{
			if (packet == null || ipHdr < 20 || ipHdr + 4 > packet.Length || want <= 0)
			{
				return 0;
			}
			VoiceFlowKey key = default(VoiceFlowKey);
			key.Src = ReadU32(packet, 12);
			key.Dst = ReadU32(packet, 16);
			key.Sport = (packet[ipHdr] << 8) | packet[ipHdr + 1];
			key.Dport = (packet[ipHdr + 2] << 8) | packet[ipHdr + 3];
			lock (VoiceFlowLock)
			{
				if (VoiceFlowCount.Count > 4096)
				{
					VoiceFlowCount.Clear();
				}
				int value;
				VoiceFlowCount.TryGetValue(key, out value);
			int num = ((bucket == 2) ? 2 : (bucket == 3 ? 1 : VoiceFlowLimit)) - value;
				if (num <= 0)
				{
					return 0;
				}
				if (num > want)
				{
					num = want;
				}
				VoiceFlowCount[key] = value + num;
				return num;
			}
		}

		private static int ClassifyVoice(byte[] p, int at, int len)
		{
			if (len < 12 || at < 0 || at + len > p.Length)
			{
				return 0;
			}
			// Голос Discord с декабря 2026 идёт QUIC поверх UDP 443: long header (0xC0-0xFF), Initial >= 1200 б.
			// RTP (0x80) и DTLS (0x16) под это условие не попадают.
			if (len >= 1200 && (p[at] & 0xC0) == 0xC0)
			{
				return 6;
			}
			if (IsDiscordIpDiscovery(p, at, len))
			{
				return 4;
			}
			if (len >= 20 && (p[at] & 0xC0) == 0 && (p[at + 1] & 0xC0) == 0)
			{
				int num = ((p[at] & 0x3F) << 8) | p[at + 1];
				int num2 = (p[at + 2] << 8) | p[at + 3];
				// STUN: magic cookie 0x2112A442 и длина, кратная 4 (nfq2/protocol.c)
				bool flagStun = num2 <= len - 20 && (num2 & 3) == 0
					&& p[at + 4] == 0x21 && p[at + 5] == 0x12 && p[at + 6] == 0xA4 && p[at + 7] == 0x42;
				if ((num == 1 || num == 17) && flagStun)
				{
					return 1;
				}
				if ((num == 2 || num == 16 || num == 257) && num2 <= len - 20)
				{
					return 3;
				}
			}
			byte b = p[at];
			if (b >= 20 && b <= 23 && len >= 13)
			{
				return 5;
			}
			if (b < 128 || b >= 192)
			{
				return 0;
			}
			return 2;
		}

		private static void VoiceLoop(int num, IntPtr voiceHandle)
		{
			byte[] array = new byte[65575];
			byte[] array2 = new byte[80];
			while (Running && Volatile.Read(ref _voiceGen) == num)
			{
				uint readLen;
				if (!WinDivertRecv(voiceHandle, array, (uint)array.Length, out readLen, array2))
				{
					if (!Running || Volatile.Read(ref _voiceGen) != num)
					{
						break;
					}
					switch (Marshal.GetLastWin32Error())
					{
					case 232:
						return;
					case 122:
						continue;
					}
					Thread.Sleep(20);
					continue;
				}
				if (Volatile.Read(ref _voiceGen) != num)
				{
					try
					{
						Send(voiceHandle, array, readLen, array2);
						break;
					}
					catch
					{
						break;
					}
				}
				try
				{
					byte b = (byte)(array2[10] & 2);
					byte b2 = (byte)(array2[10] & 8);
					byte b3 = (byte)(array2[10] & 0x10);
					if (b == 0 && b2 == 0 && b3 == 0)
					{
						Interlocked.Increment(ref _voiceIn);
						if (readLen >= 28)
						{
							int num2 = (array[0] & 0xF) * 4;
							int num3 = (int)readLen - num2 - 8;
							int num4 = ClassifyVoice(array, num2 + 8, num3);
							if (num4 >= 0 && num4 < 6)
							{
								Interlocked.Increment(ref _vkind[num4]);
							}
							int num5 = (array[num2 + 2] << 8) | array[num2 + 3];
							string sni = "voice:in:" + num4 + ":" + num5;
							object[] array3 = new object[7] { " голос: ВХОДЯЩИЙ ", null, null, null, null, null, null };
							string text;
							switch (num4)
							{
							default:
								text = "чужой";
								break;
							case 4:
								text = "IP Discovery";
								break;
							case 3:
								text = "STUN-ответ";
								break;
							case 2:
								text = "RTP/RTCP";
								break;
							case 1:
								text = "STUN-запрос";
								break;
							}
							array3[1] = text;
							array3[2] = " на порт ";
							array3[3] = num5;
							array3[4] = " (";
							array3[5] = num3;
							array3[6] = " б)";
							LogFirst(sni, string.Concat(array3));
						}
						Send(voiceHandle, array, readLen, array2);
						continue;
					}
					if (b2 != 0 || b == 0 || b3 != 0)
					{
						Send(voiceHandle, array, readLen, array2);
						continue;
					}
					int num6 = (array[0] & 0xF) * 4;
					if (num6 < 20 || readLen < num6 + 8)
					{
						Send(voiceHandle, array, readLen, array2);
						continue;
					}
					int len = (int)readLen - num6 - 8;
					int num7 = ClassifyVoice(array, num6 + 8, len);
						// DoH-резолверы: подделка QUIC Initial к 8.8.8.8/1.1.1.1 ломает DNS, а не помогает голосу
						if (IsDnsResolver(array, num6)) num7 = 0;
					if (num7 == 0)
					{
						Send(voiceHandle, array, readLen, array2);
						continue;
					}
					int num8 = (array[num6 + 2] << 8) | array[num6 + 3];
					if (num7 >= 0 && num7 < 6)
					{
						Interlocked.Increment(ref _vkind[num7]);
					}
					string text2;
					switch (num7)
					{
					default:
						text2 = "STUN-ответ";
						break;
					case 2:
						text2 = "RTP/RTCP";
						break;
					case 5:
						text2 = "DTLS";
						break;
					case 4:
						text2 = "IP Discovery";
						break;
					case 6:
						text2 = "QUIC";
						break;
					case 1:
						text2 = "STUN";
						break;
					}
					string text3 = text2;
					LogFirst("voice:seen:" + num7 + ":" + num8, " голос: " + text3 + " на порт " + num8);
					// Диагностика: первый пакет каждого 4-tuple — видно, с чего начинается поток.
					LogFirst("voice:new:" + num8 + ":" + num7, " голос: поток → " + array[16] + "." + array[17] + "." + array[18] + "." + array[19] + ":" + num8 + ", первый вид " + num7 + ", размер " + (readLen - num6 - 8));
					// Как --dpi-desync-any-protocol=1 в zapret: подделка на любой первый пакет потока,
					// но бюджет у STUN/Discovery и у RTP/DTLS раздельный — медиа не съедает обход.
					// Как --payload=discord_ip_discovery,stun в zapret 2.0.0: подделка только для STUN и IP Discovery.
					// На RTP/DTLS её пускать нельзя — ломает демонстрацию экрана (проверено на 2.29.55/2.29.56).
					// QUIC-голос: подделки Initial (как --filter-l7=quic --dpi-desync=fake), отдельный бюджет.
					if (num7 == 6)
					{
						int allowedQuic = VoiceFlowAllows(array, num6, 4, 2);
						if (allowedQuic > 0)
						{
							SendQuicFake(array, readLen, array2, num6, voiceHandle, QuicBlob2);
							SendQuicFake(array, readLen, array2, num6, voiceHandle, QuicBlob2);
							SendQuicFake(array, readLen, array2, num6, voiceHandle, QuicBlob3);
						}
					}
					if (num7 == 1 || num7 == 4)
					{
						// Эталон Flowseal general.bat: на каждый исходящий Discovery/STUN в голосовых портах —
						// fake:blob=ACTIVE_DISCORD:repeats=6 без cutoff, затем оригинал. Бюджет на поток не ограничиваем:
						// STUN/Discovery идут только на установлении соединения (единицы пакетов).
						{
							SendVoiceFake(voiceHandle, array, num6, array2, VoiceRepeats, num7);
							// L7: приманка только для IP Discovery и STUN (как --payload=discord_ip_discovery,stun в zapret 2.0.0);
							// на RTP/DTLS её пускать нельзя — ломает голосовой поток.
							if (VoiceQuicDecoy && (num7 == 1 || num7 == 4))
							{
								SendQuicFake(array, readLen, array2, num6, voiceHandle, QuicBlob2);
								SendQuicFake(array, readLen, array2, num6, voiceHandle, QuicBlob2);
								SendQuicFake(array, readLen, array2, num6, voiceHandle, QuicBlob3);
							}
					}
					}
					Send(voiceHandle, array, readLen, array2);
				}
				catch
				{
					try
					{
						Send(voiceHandle, array, readLen, array2);
					}
					catch
					{
					}
				}
			}
		}

		private static byte[] StunFakePayload()
		{
			return new byte[20]
			{
				0, 1, 0, 0, 33, 18, 164, 66, 0, 0,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0
			};
		}

		private static byte[] DiscFakePayload()
		{
			byte[] array = new byte[74];
			array[0] = 0;
			array[1] = 1;
			array[2] = 0;
			array[3] = 70;
			array[4] = 0;
			array[5] = 0;
			array[6] = 0;
			array[7] = 0;
			return array;
		}

		private static byte[] RtpFakePayload()
		{
			return new byte[12]
			{
				128, 200, 0, 1, 0, 0, 0, 0, 0, 0,
				0, 1
			};
		}

		private static byte[] DtlsFakePayload()
		{
			return new byte[69]
			{
				22, 254, 253, 0, 0, 0, 0, 0, 0, 0,
				0, 0, 56, 1, 0, 0, 44, 0, 0, 0,
				0, 0, 0, 0, 44, 254, 253, 0, 0, 0,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
				0, 0, 2, 19, 1, 1, 0, 0, 0
			};
		}

		private static byte[] BuildVoiceFake(byte[] packet, int ipHdr, int kind)
		{
			if (packet == null)
			{
				return null;
			}
			if (ipHdr < 20 || ipHdr + 8 > packet.Length)
			{
				return null;
			}
			byte[] array;
			// как в zapret 2.0.0: ACTIVE_DISCORD только для поддерживаемых голосовых видов
			if (_voiceTemplate != null && _voiceTemplate.Length > 0 && (kind == 1 || kind == 2 || kind == 4 || kind == 5))
			{
				array = _voiceTemplate;
			}
			else
			{
				switch (kind)
				{
				case 4:
					array = DiscFakePayload();
					break;
				case 1:
					array = StunFakePayload();
					break;
				case 2:
					array = RtpFakePayload();
					break;
				case 5:
					array = DtlsFakePayload();
					break;
				default:
					array = null;
					break;
				}
			}
			if (array == null || array.Length == 0)
			{
				return null;
			}
			int num = ipHdr + 8;
			int num2 = num + array.Length;
			if (num2 > 65535)
			{
				return null;
			}
			byte[] array2 = new byte[num2];
			Buffer.BlockCopy(packet, 0, array2, 0, num);
			Buffer.BlockCopy(array, 0, array2, num, array.Length);
			array2[2] = (byte)(num2 >> 8);
			array2[3] = (byte)(num2 & 0xFF);
			array2[4] = 0;
			array2[5] = 0;
			// TTL как у оригинала: в Flowseal ip_ttl не задан, fake живёт столько же, сколько настоящий пакет
			array2[8] = packet[8];
			int num3 = 8 + array.Length;
			array2[ipHdr + 4] = (byte)(num3 >> 8);
			array2[ipHdr + 5] = (byte)(num3 & 0xFF);
			array2[ipHdr + 6] = 0;
			array2[ipHdr + 7] = 0;
			return array2;
		}

		private static void SendVoiceFake(IntPtr hnd, byte[] packet, int ipHdr, byte[] addr, int repeats, int kind)
		{
			byte[] array = BuildVoiceFake(packet, ipHdr, kind);
			if (array == null)
			{
				LogFirst("voice:null", " подделка не собралась (нагрузка по типу)");
				return;
			}
			if (hnd == IntPtr.Zero || hnd == new IntPtr(-1))
			{
				LogFirst("voice:nohandle", " голосовой хендл закрыт, подделка не ушла");
				return;
			}
			int num = array.Length;
			byte[] array2 = new byte[80];
			Buffer.BlockCopy(addr, 0, array2, 0, 80);
			array2[10] = (byte)(array2[10] | 0x20 | 0x40);
			if (!WinDivertHelperCalcChecksums(array, (uint)num, array2, 0uL))
			{
				LogFirst("voice:sum", " подделка не собралась: контрольные суммы не посчитаны");
				return;
			}
			uint num2 = 0u;
			int num3 = 0;
			int num4 = 0;
			for (int i = 0; i < repeats; i++)
			{
				num2 = 0u;
				if (WinDivertSend(hnd, array, (uint)num, out num2, array2) && num2 == (uint)num)
				{
					num3++;
					continue;
				}
				num4 = Marshal.GetLastWin32Error();
				break;
			}
			if (num3 > 0)
			{
				Interlocked.Add(ref _voiceFakes, num3);
				LogFirst("voice:ok", " поддельный голосовой пакет ушёл (" + num3 + "×" + array.Length + " б, TTL " + 4 + ")");
			}
			else
			{
				LogFirst("voice:fail", " поддельный голосовой пакет не ушёл: код " + num4);
			}
		}

    }
}

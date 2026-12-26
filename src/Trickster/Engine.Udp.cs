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

		private sealed class UdpSession
		{
			public readonly IntPtr Handle;

			public Thread Thread;

			public volatile bool Stopped;

			public volatile bool Started;

			public UdpSession(IntPtr handle)
			{
				Handle = handle;
			}
		}

		private sealed class GameSession
		{
			public readonly IntPtr Handle;

			public Thread Thread;

			public volatile bool Stopped;

			public volatile bool Started;

			public GameSession(IntPtr handle)
			{
				Handle = handle;
			}
		}

		private const string GameFilter = "outbound and udp and not loopback and udp.DstPort >= 1024 and udp.DstPort != 443 and udp.DstPort != 3478 and udp.DstPort != 5349 and (udp.DstPort < 19294 or udp.DstPort > 19344) and (udp.DstPort < 50000 or udp.DstPort > 50100) and (udp.DstPort < 19302 or udp.DstPort > 19309)";

		private const string QuicBlob2B64 = "wwAAAAEIeOeYRrvzeYQAAESesuIbTYvML8k+74FJlUpbpjZLkRkbfQ7pPzj/kZL9Fu+3ogPlQ8dyMeP89o8Auy/DSwZbokLfGeuOwoSnfRtQe3OzcZK8imo9mFgmDBxr+y10Kbw8odbQHHk3KTKRDD0/8g5SJAkQBIKWNLqrjZ3+1tCq9p6GcDAc3qo+UCwnJkD6S+3zJDKp/T605OBNXZ0CWT78aGf6p7S4qYfZIhlTwaLpC3DRfnoU6fjOealCm82TouI15OZz2SddeAM94DLpdzpR6RsiF50yvp6XhGGrtG4aqVV+SzXrwxUkgyMrL8hjMlEGvRjXS7KHVda1WHEENZabAalpnEbSY4+7q+Tr21kWGdnpaXbSUHc9b+m8+EjZ9uSeFiAaTZuqjCrg8Awq/bM9kmxDHbj0SrXxGSUovKcBmjQg7N8N641Stbd0FYC2MKELnYtR3ZaDLCwz0eZsJKze/qh+ta8RSm0E97GPcKXE17ZdbfVt/eF+77Aq+J85nWxlCheLfrBJqNN2DDbV56uKq/9VIWHR29TXY/vWQ0UHzPn5KpG9VO2M4wjMzZoNfgTY9YcA+ClVuFOM0BHuCg6x2LAtsR8+Ofr6F0hh/BJzTmL1+dWoznqhCeW+PC4x9NQde8tShTbnhFpwuCRL1S0c+Py2rvQJtGzbj9NQCz+jHaSTpZ35hbdQabjb6jWtKB2Ws/tc3WSZgzVVSXLD2dOgwXCwbhp7vbEsQzBPAG8zcg01mp3zV3bA9u0N66Ne0on5Y30UI79cXsBhwuqivmYW2xpHNT+o8LL7ZhmimySIExeyLDWSOSSfPu33tffnIl4Pjl48p0G3BRdr3SnqhmW1DQFKl1XODREQTAwL5dYu00NgZ9gE9NHj6UGv0Wim7q9FVzLTK3C0nUrs2EVPBZhOcKaOgOHz8L4T06vK02haE+J/n1NsKxQffG9eOsZvmY/G8iAPd4rnRQV8w1vEPgcwyIgpAfREMDEjDZo0RLpAdW4HQ0gBmuFjeKSQ3yRQhRawu4mkrZOf6vfZRS6Wt74wx0s4CUSUwVyyU+WgHMPnWTrljlkoz61LHXDtedEZbg/lD1vjA3pt2/rYmYxmz7+P8+0ozYu4WAlRxG+BwMWZP0qvnwNQNtYUEHb9i/ffKVcW/IHO7/nSSb4JII/z5+oH7otIVVHSEqhxdAWZsDzKjCFInpRjxGL3awJBHnq+ULxEB3+nQbL6sQCjexBGocISAJ9oSXItUcPc6tBxeA/L97oMOpOyFMjR/OTYNWRJjKcDEw7UugROORI+ODAsOpgLte4By2IsGyMp7Ehsi45ZNYgT+OleAgSdkK0EIbkWgQE30NAVIERobsj6FGuIKLzlpVEIb296FBO7PbnJX3wtMjn3zF1wTxlKWyJJc/QshKIFdu9iOKzmx09T+RJuNApwts1ITGtRDc/RiHX6Zuihxw2lZHiKUXKyuNz1EzOj8shdnD8CkEawlP+301xKA9Gha+qp7SeDdC+KqFHKDFxkknOqOB3ZDJUijL+9n7RbDu32TGnEaaJCkE+VQEr94woNA8SxigFvW7dKtpFOzhCZz0HlFAkl+pSyn0EeAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

		private const string QuicBlob3B64 = "2xoqOkoI5b6c491vqogI30E/o1JJtMEAQe3OI/5GEH7WbaioHQKuvq38JDVZhaSijplW7a9YpgunBz7HX+CLIDUvVSb/NvgUbFTSoX3sVbIWHE2jS03h0eyJDWi/06xqGJip2TcoyzkVd/0JgnEkbn19MqVqegDssn3C+lyqJ5DSEevJK7kpzxBqoQNFppcgnT1VzlSlKWzPQQxEqxXFwEUjf6bNGmGHa50JUpcNswS40b7MTYZLDOIOKNu13XHJnT6DL+0CnI6x/Xi7Zpsxezu8t7oqxuEAkdFDDktCMUepjcLQkYlj1tTsZPBimxKFqXW4LS+Pgx4A7KbRSHfclWaXzWUNfTN+y6OQxd/vGTVj2iYmYiPw82rSdWkPALGFC1eXnVV+sHQ/MgU2v4upflq7zRZ3M/Wb9n9Hqhwayh9xw/P4pVrMOsKPpuvMnPIChvWyimHIwKmQ1zFwGICCAOGWoWpxewANK47aQ/7MTc637PrPfXhGy86t4BTFdob+InNs9WnSv53IoEjIyWXnPBhK+tKeNGyhKDyFWpYlDlBAa5FrLrjqpue1YYwBqP6LNmY4qdcJE/+zL5v6RFytx5BVsbdRWXaeBZzxvK8kQDC6QH/q0FaPDQBkmCl6sb5dp1ux+B1WnwmBcQcyBYpfz3bWOJGfSuJo+tNEGNWpzSpqevTFs+R2AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

		private static UdpSession _quic;

		private static readonly object QuicLock = new object();

		private static byte[] _quicTemplate;

		private static long _quicFakes;

		private static GameSession _game;

		private static readonly object GameLock = new object();

		private static long _gameFakes;

		internal static bool UdpUnknownSetting = false;

		internal static bool UdpLenOn = true;

		internal static int UdpLenMin = 1200;

		internal static int UdpLenMax = 1300;

        // как udplen:increment в zapret: добить QUIC Initial на 32 байта, но не больше UdpLenMax
        internal static int UdpLenIncrement = 32;

		internal static bool QuicUpgradeOn = false;

		private static long _udpLenPads;
		private static long _udpFrags;

		private static long _quicUpgrades;

		private static byte[] _quicBlob2;

		private static byte[] _quicBlob3;

		public static int GameFakeCount
		{
			get
			{
				return (int)Interlocked.Read(ref _gameFakes);
			}
		}

		public static int QuicFakeCount
		{
			get
			{
				return (int)Interlocked.Read(ref _quicFakes);
			}
		}

		public static long UdpLenCount
		{
			get
			{
				return Interlocked.Read(ref _udpLenPads);
			}
		}

		public static long QuicUpgradeCount
		{
			get
			{
				return Interlocked.Read(ref _quicUpgrades);
			}
		}

		private static byte[] QuicBlob2
		{
			get
			{
				if (_quicBlob2 == null)
				{
					_quicBlob2 = Convert.FromBase64String("wwAAAAEIeOeYRrvzeYQAAESesuIbTYvML8k+74FJlUpbpjZLkRkbfQ7pPzj/kZL9Fu+3ogPlQ8dyMeP89o8Auy/DSwZbokLfGeuOwoSnfRtQe3OzcZK8imo9mFgmDBxr+y10Kbw8odbQHHk3KTKRDD0/8g5SJAkQBIKWNLqrjZ3+1tCq9p6GcDAc3qo+UCwnJkD6S+3zJDKp/T605OBNXZ0CWT78aGf6p7S4qYfZIhlTwaLpC3DRfnoU6fjOealCm82TouI15OZz2SddeAM94DLpdzpR6RsiF50yvp6XhGGrtG4aqVV+SzXrwxUkgyMrL8hjMlEGvRjXS7KHVda1WHEENZabAalpnEbSY4+7q+Tr21kWGdnpaXbSUHc9b+m8+EjZ9uSeFiAaTZuqjCrg8Awq/bM9kmxDHbj0SrXxGSUovKcBmjQg7N8N641Stbd0FYC2MKELnYtR3ZaDLCwz0eZsJKze/qh+ta8RSm0E97GPcKXE17ZdbfVt/eF+77Aq+J85nWxlCheLfrBJqNN2DDbV56uKq/9VIWHR29TXY/vWQ0UHzPn5KpG9VO2M4wjMzZoNfgTY9YcA+ClVuFOM0BHuCg6x2LAtsR8+Ofr6F0hh/BJzTmL1+dWoznqhCeW+PC4x9NQde8tShTbnhFpwuCRL1S0c+Py2rvQJtGzbj9NQCz+jHaSTpZ35hbdQabjb6jWtKB2Ws/tc3WSZgzVVSXLD2dOgwXCwbhp7vbEsQzBPAG8zcg01mp3zV3bA9u0N66Ne0on5Y30UI79cXsBhwuqivmYW2xpHNT+o8LL7ZhmimySIExeyLDWSOSSfPu33tffnIl4Pjl48p0G3BRdr3SnqhmW1DQFKl1XODREQTAwL5dYu00NgZ9gE9NHj6UGv0Wim7q9FVzLTK3C0nUrs2EVPBZhOcKaOgOHz8L4T06vK02haE+J/n1NsKxQffG9eOsZvmY/G8iAPd4rnRQV8w1vEPgcwyIgpAfREMDEjDZo0RLpAdW4HQ0gBmuFjeKSQ3yRQhRawu4mkrZOf6vfZRS6Wt74wx0s4CUSUwVyyU+WgHMPnWTrljlkoz61LHXDtedEZbg/lD1vjA3pt2/rYmYxmz7+P8+0ozYu4WAlRxG+BwMWZP0qvnwNQNtYUEHb9i/ffKVcW/IHO7/nSSb4JII/z5+oH7otIVVHSEqhxdAWZsDzKjCFInpRjxGL3awJBHnq+ULxEB3+nQbL6sQCjexBGocISAJ9oSXItUcPc6tBxeA/L97oMOpOyFMjR/OTYNWRJjKcDEw7UugROORI+ODAsOpgLte4By2IsGyMp7Ehsi45ZNYgT+OleAgSdkK0EIbkWgQE30NAVIERobsj6FGuIKLzlpVEIb296FBO7PbnJX3wtMjn3zF1wTxlKWyJJc/QshKIFdu9iOKzmx09T+RJuNApwts1ITGtRDc/RiHX6Zuihxw2lZHiKUXKyuNz1EzOj8shdnD8CkEawlP+301xKA9Gha+qp7SeDdC+KqFHKDFxkknOqOB3ZDJUijL+9n7RbDu32TGnEaaJCkE+VQEr94woNA8SxigFvW7dKtpFOzhCZz0HlFAkl+pSyn0EeAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=");
				}
				return _quicBlob2;
			}
		}

		private static byte[] QuicBlob3
		{
			get
			{
				if (_quicBlob3 == null)
				{
					_quicBlob3 = Convert.FromBase64String("2xoqOkoI5b6c491vqogI30E/o1JJtMEAQe3OI/5GEH7WbaioHQKuvq38JDVZhaSijplW7a9YpgunBz7HX+CLIDUvVSb/NvgUbFTSoX3sVbIWHE2jS03h0eyJDWi/06xqGJip2TcoyzkVd/0JgnEkbn19MqVqegDssn3C+lyqJ5DSEevJK7kpzxBqoQNFppcgnT1VzlSlKWzPQQxEqxXFwEUjf6bNGmGHa50JUpcNswS40b7MTYZLDOIOKNu13XHJnT6DL+0CnI6x/Xi7Zpsxezu8t7oqxuEAkdFDDktCMUepjcLQkYlj1tTsZPBimxKFqXW4LS+Pgx4A7KbRSHfclWaXzWUNfTN+y6OQxd/vGTVj2iYmYiPw82rSdWkPALGFC1eXnVV+sHQ/MgU2v4upflq7zRZ3M/Wb9n9Hqhwayh9xw/P4pVrMOsKPpuvMnPIChvWyimHIwKmQ1zFwGICCAOGWoWpxewANK47aQ/7MTc637PrPfXhGy86t4BTFdob+InNs9WnSv53IoEjIyWXnPBhK+tKeNGyhKDyFWpYlDlBAa5FrLrjqpue1YYwBqP6LNmY4qdcJE/+zL5v6RFytx5BVsbdRWXaeBZzxvK8kQDC6QH/q0FaPDQBkmCl6sb5dp1ux+B1WnwmBcQcyBYpfz3bWOJGfSuJo+tNEGNWpzSpqevTFs+R2AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");
				}
				return _quicBlob3;
			}
		}

		private static void UdpLoop(UdpSession s)
		{
			byte[] array = new byte[65575];
			byte[] array2 = new byte[80];
			while (!s.Stopped && Running)
			{
				uint readLen;
				if (!WinDivertRecv(s.Handle, array, (uint)array.Length, out readLen, array2))
				{
					if (s.Stopped)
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
				try
				{
					byte b = (byte)(array2[10] & 2);
					byte b2 = (byte)(array2[10] & 8);
					byte b3 = (byte)(array2[10] & 0x10);
					if (b2 != 0 || b == 0 || b3 != 0)
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					int num = (array[0] & 0xF) * 4;
					if (num < 20 || readLen < num + 8)
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					int num2 = (int)readLen - num - 8;
					if (num2 < 1200 || (array[num + 8] & 0x80) == 0)
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					uint num3 = (uint)((array[16] << 24) | (array[17] << 16) | (array[18] << 8) | array[19]);
					bool flag;
					lock (Sync)
					{
						flag = TargetIps.Contains(num3);
					}
					if (!flag)
					{
						flag = IsBlockedIp(num3);
					}
					LogFirst("quic:seen:" + num3, " QUIC Initial → " + array[16] + "." + array[17] + "." + array[18] + "." + array[19] + (flag ? " (цель)" : " (не цель)"));
					if (IsDnsResolver(array, num))
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					if (flag)
					{
						if (UdpFrag2On && SendUdpFrag2(array, readLen, array2, num, s.Handle, UdpFrag2Pos))
						{
							continue;
						}
						// подделка QUIC Initial с SNI googlevideo (zapret2 files/fake, 1200 + пара kyber 1230+1230)
						byte[] quicBlob = Blobs.QuicGooglevideo;
						SendQuicFake(array, readLen, array2, num, s.Handle, quicBlob);
						SendQuicFake(array, readLen, array2, num, s.Handle, quicBlob);
						SendQuicFake(array, readLen, array2, num, s.Handle, Blobs.QuicGooglevideoKyber1);
						SendQuicFake(array, readLen, array2, num, s.Handle, Blobs.QuicGooglevideoKyber2);
						if (QuicUpgradeOn)
						{
							SendQuicUpgrade(array, readLen, array2, num, s.Handle);
						}
						if (UdpLenOn)
						{
							readLen = PadUdp(array, readLen, array2);
						}
					}
					Send(s.Handle, array, readLen, array2);
				}
				catch
				{
					try
					{
						Send(s.Handle, array, readLen, array2);
					}
					catch
					{
					}
				}
			}
		}

		/// <summary>Выравнивание длины UDP как udplen:increment в zapret: добить на UdpLenIncrement, зажать в UdpLenMin..UdpLenMax.</summary>
		private static uint PadUdp(byte[] packet, uint readLen, byte[] addr)
		{
			int num = (packet[0] & 0xF) * 4;
			int num2 = (int)readLen - num - 8;
			if (num2 <= 0)
			{
				return readLen;
			}
			// zapret2 (zapret-antidpi.lua:1277-1316): min/max — ФИЛЬТР, а не зажим.
			int newPayload = UdpLenPayload(num2);
			if (newPayload <= 0)
			{
				return readLen;
			}
			int num4 = num + 8 + newPayload;
			if (num4 > 65535 || num4 > packet.Length)
			{
				return readLen;
			}
			byte b = packet[2];
			byte b2 = packet[3];
			byte b3 = packet[num + 4];
			byte b4 = packet[num + 5];
			for (int i = (int)readLen; i < num4; i++)
			{
				packet[i] = 0;
			}
			packet[2] = (byte)(num4 >> 8);
			packet[3] = (byte)num4;
			int udpLen = newPayload + 8;
			packet[num + 4] = (byte)(udpLen >> 8);
			packet[num + 5] = (byte)udpLen;
			bool flag;
			try
			{
				flag = WinDivertHelperCalcChecksums(packet, (uint)num4, addr, 0uL);
			}
			catch
			{
				flag = false;
			}
			if (!flag)
			{
				packet[2] = b;
				packet[3] = b2;
				packet[num + 4] = b3;
				packet[num + 5] = b4;
				for (int j = (int)readLen; j < num4; j++)
				{
					packet[j] = 0;
				}
				return readLen;
			}
			Interlocked.Increment(ref _udpLenPads);
			return (uint)num4;
		}

		/// <summary>Новая длина нагрузки после udplen: -1 — пакет не трогаем (семантика zapret2).</summary>
		internal static int UdpLenPayload(int payload)
		{
			if (payload < UdpLenMin || payload > UdpLenMax)
			{
				return -1;
			}
			int result = payload + UdpLenIncrement;
			if (result <= 0)
			{
				return -1;
			}
			return result;
		}
		private static void SendQuicUpgrade(byte[] packet, uint readLen, byte[] addr, int ipHdr, IntPtr handle)
		{
			int num = ipHdr + 8;
			int num2 = (int)readLen - num;
			if (num2 < 7 || packet[num + 1] != 0 || packet[num + 2] != 0 || packet[num + 3] != 0 || packet[num + 4] != 1)
			{
				return;
			}
			int num3 = packet[num + 5];
			if (num3 < 8 || num3 > 20)
			{
				return;
			}
			int num4 = num + 6 + num3;
			if (num4 >= num + num2)
			{
				return;
			}
			int num5 = packet[num4];
			if (num5 > 20)
			{
				return;
			}
			int num6 = num4 + 1 + num5;
			if (num6 > num + num2)
			{
				return;
			}
			int num7 = num6 - (num + 5);
			int num8 = 5 + num7;
			int num9 = ((num8 > 1200) ? num8 : 1200);
			int num10 = ipHdr + 8 + num9;
			byte[] array = new byte[num10];
			Array.Copy(packet, 0, array, 0, ipHdr + 8);
			array[num] = 208;
			array[num + 1] = 107;
			array[num + 2] = 51;
			array[num + 3] = 67;
			array[num + 4] = 207;
			Array.Copy(packet, num + 5, array, num + 5, num7);
			array[2] = (byte)(num10 >> 8);
			array[3] = (byte)num10;
			array[ipHdr + 4] = (byte)(num9 >> 8);
			array[ipHdr + 5] = (byte)num9;
			try
			{
				if (!WinDivertHelperCalcChecksums(array, (uint)num10, addr, 0uL))
				{
					return;
				}
			}
			catch
			{
				return;
			}
			try
			{
				Send(handle, array, (uint)num10, addr);
				Interlocked.Increment(ref _quicUpgrades);
			}
			catch
			{
			}
		}

		// Разрезание UDP-датаграммы на две части: DPI не собирает QUIC Initial из нескольких датаграмм,
		// поэтому видит только обрывок заголовка. Так работает quic-режим zapret (split2).
		private static void SendUdpSplit(byte[] packet, uint readLen, byte[] addr, int ipHdr, IntPtr handle, int cut)
		{
			int total = (int)readLen - ipHdr - 8;
			if (total < cut + 8 || cut < 1)
			{
				return;
			}
			SendUdpPart(packet, readLen, addr, ipHdr, handle, 0, cut);
			SendUdpPart(packet, readLen, addr, ipHdr, handle, cut, total - cut);
		}

		private static void SendUdpPart(byte[] packet, uint readLen, byte[] addr, int ipHdr, IntPtr handle, int from, int count)
		{
			int hdr = ipHdr + 8;
			int num = hdr + count;
			if (num > 65535)
			{
				return;
			}
			byte[] array = new byte[num];
			Buffer.BlockCopy(packet, 0, array, 0, hdr);
			Buffer.BlockCopy(packet, hdr + from, array, hdr, count);
			array[2] = (byte)(num >> 8);
			array[3] = (byte)(num & 0xFF);
			array[4] = 0;
			array[5] = 0;
			array[10] = 0;
			array[11] = 0;
			int num2 = count + 8;
			array[ipHdr + 4] = (byte)(num2 >> 8);
			array[ipHdr + 5] = (byte)(num2 & 0xFF);
			array[ipHdr + 6] = 0;
			array[ipHdr + 7] = 0;
			FillIpChecksum(array, ipHdr);
			byte[] array2 = new byte[80];
			Buffer.BlockCopy(addr, 0, array2, 0, 80);
			try
			{
				Send(handle, array, (uint)num, array2);
				Interlocked.Increment(ref _voiceFakes);
			}
			catch
			{
			}
		}

		private static void SendQuicFake(byte[] packet, uint readLen, byte[] addr, int ipHdr, IntPtr handle, byte[] tpl)
		{
			if (tpl == null || tpl.Length < 100)
			{
				return;
			}
			int num = ipHdr + 8;
			int num2 = num + tpl.Length;
			if (num2 <= 65535)
			{
				byte[] array = new byte[num2];
				Buffer.BlockCopy(packet, 0, array, 0, num);
				Buffer.BlockCopy(tpl, 0, array, num, tpl.Length);
				array[2] = (byte)(num2 >> 8);
				array[3] = (byte)(num2 & 0xFF);
				array[4] = 0;
				array[5] = 0;
				array[10] = 0;
				array[11] = 0;
				array[8] = 4;
				int num3 = 8 + tpl.Length;
				array[ipHdr + 4] = (byte)(num3 >> 8);
				array[ipHdr + 5] = (byte)(num3 & 0xFF);
				array[ipHdr + 6] = 0;
				array[ipHdr + 7] = 0;
				byte[] array2 = new byte[80];
				Buffer.BlockCopy(addr, 0, array2, 0, 80);
				array2[10] = (byte)(array2[10] | 0x20 | 0x40);
				bool flag = WinDivertHelperCalcChecksums(array, (uint)num2, array2, 0uL);
				uint writeLen = 0u;
				if (flag && handle != IntPtr.Zero && WinDivertSend(handle, array, (uint)num2, out writeLen, array2) && writeLen == (uint)num2)
				{
					Interlocked.Increment(ref _quicFakes);
					LogFirst("quic:ok", " поддельный QUIC Initial ушёл (" + tpl.Length + " б)");
					return;
				}
				LogFirst("quic:fail", " поддельный QUIC Initial не ушёл: код " + Marshal.GetLastWin32Error() + ", checksums=" + flag + ", total=" + num2);
			}
		}

		private static void ShutdownGame()
		{
			GameSession game;
			lock (GameLock)
			{
				game = _game;
				_game = null;
			}
			ShutdownGameSession(game);
		}

		private static void ShutdownGameSession(GameSession s)
		{
			if (s == null)
			{
				return;
			}
			s.Stopped = true;
			try
			{
				if (s.Handle != IntPtr.Zero)
				{
					WinDivertShutdown(s.Handle, 3);
				}
			}
			catch
			{
			}
			if (!s.Started)
			{
				try
				{
					if (s.Handle != IntPtr.Zero)
					{
						WinDivertClose(s.Handle);
					}
					return;
				}
				catch
				{
					return;
				}
			}
			bool flag = false;
			try
			{
				flag = s.Thread.Join(1500);
			}
			catch
			{
				flag = false;
			}
			if (flag)
			{
				try
				{
					if (s.Handle != IntPtr.Zero)
					{
						WinDivertClose(s.Handle);
					}
					return;
				}
				catch
				{
					return;
				}
			}
			Thread thread = new Thread(() =>
			{
				bool flag2 = false;
				try
				{
					flag2 = s.Thread.Join(15000);
				}
				catch
				{
					flag2 = false;
				}
				try
				{
					if (flag2 && s.Handle != IntPtr.Zero)
					{
						WinDivertClose(s.Handle);
					}
				}
				catch
				{
				}
			});
			thread.IsBackground = true;
			thread.Name = "Trickster-udp-unknown-close";
			thread.Start();
		}

		private static void ShutdownQuic()
		{
			UdpSession s;
			lock (QuicLock)
			{
				s = _quic;
				_quic = null;
			}
			if (s == null)
			{
				return;
			}
			s.Stopped = true;
			try
			{
				if (s.Handle != IntPtr.Zero)
				{
					WinDivertShutdown(s.Handle, 3);
				}
			}
			catch
			{
			}
			if (!s.Started)
			{
				try
				{
					if (s.Handle != IntPtr.Zero)
					{
						WinDivertClose(s.Handle);
					}
					return;
				}
				catch
				{
					return;
				}
			}
			bool flag = false;
			try
			{
				flag = s.Thread.Join(1500);
			}
			catch
			{
				flag = false;
			}
			if (flag)
			{
				try
				{
					if (s.Handle != IntPtr.Zero)
					{
						WinDivertClose(s.Handle);
					}
					return;
				}
				catch
				{
					return;
				}
			}
			Thread thread = new Thread(() =>
			{
				bool flag2 = false;
				try
				{
					flag2 = s.Thread.Join(15000);
				}
				catch
				{
					flag2 = false;
				}
				try
				{
					if (flag2 && s.Handle != IntPtr.Zero)
					{
						WinDivertClose(s.Handle);
					}
				}
				catch
				{
				}
			});
			thread.IsBackground = true;
			thread.Name = "Trickster-quic-close";
			thread.Start();
		}

		private static void GameLoop(GameSession s)
		{
			byte[] array = new byte[65575];
			byte[] array2 = new byte[80];
			while (!s.Stopped && Running)
			{
				uint readLen;
				if (!WinDivertRecv(s.Handle, array, (uint)array.Length, out readLen, array2))
				{
					if (s.Stopped || !Running)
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
				try
				{
					byte b = (byte)(array2[10] & 2);
					byte b2 = (byte)(array2[10] & 8);
					byte b3 = (byte)(array2[10] & 0x10);
					if (b2 != 0 || b == 0 || b3 != 0)
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					int num = (array[0] & 0xF) * 4;
					if (num < 20 || readLen < (uint)(num + 8))
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					bool flag;
					lock (Sync)
					{
						flag = TargetIps.Contains(DstIp(array, num));
					}
					if (!flag)
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					int num2 = (int)readLen - num - 8;
					if (num2 < 8)
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					int num3 = ClassifyVoice(array, num + 8, num2);
					if (num3 == 1 || num3 == 3 || num3 == 4)
					{
						Send(s.Handle, array, readLen, array2);
						continue;
					}
					SendUdpUnknownFake(s.Handle, array, readLen, array2, num);
					Send(s.Handle, array, readLen, array2);
				}
				catch
				{
					try
					{
						Send(s.Handle, array, readLen, array2);
					}
					catch
					{
					}
				}
			}
		}

		internal static byte[] BuildUdpFake(byte[] packet, uint readLen, int ipHdr)
		{
			if (packet == null)
			{
				return null;
			}
			if (ipHdr < 20 || ipHdr > 60 || (int)readLen <= ipHdr + 8 || (int)readLen > 65535 || (int)readLen > packet.Length)
			{
				return null;
			}
			byte[] array = new byte[readLen];
			Buffer.BlockCopy(packet, 0, array, 0, (int)readLen);
			array[2] = (byte)((int)readLen >> 8);
			array[3] = (byte)(readLen & 0xFF);
			array[4] = 0;
			array[5] = 0;
			array[8] = 4;
			array[10] = 0;
			array[11] = 0;
			FillIpChecksum(array, ipHdr);
			// как ACTIVE_GAME в zapret 2.0.0: подделка несёт свою заготовку, а не наш payload
			byte[] activeGame = Blobs.ActiveGame;
			if (activeGame != null && activeGame.Length > 0 && ipHdr + 8 + activeGame.Length <= 65535)
			{
				int num2 = ipHdr + 8 + activeGame.Length;
				byte[] array2 = new byte[num2];
				Buffer.BlockCopy(array, 0, array2, 0, ipHdr + 8);
				Buffer.BlockCopy(activeGame, 0, array2, ipHdr + 8, activeGame.Length);
				array2[2] = (byte)(num2 >> 8);
				array2[3] = (byte)num2;
				int num3 = activeGame.Length + 8;
				array2[ipHdr + 4] = (byte)(num3 >> 8);
				array2[ipHdr + 5] = (byte)num3;
				array2[ipHdr + 6] = 0;
				array2[ipHdr + 7] = 0;
				array2[10] = 0;
				array2[11] = 0;
				FillIpChecksum(array2, ipHdr);
				return array2;
			}
			return array;
		}

		private static void SendUdpUnknownFake(IntPtr handle, byte[] packet, uint readLen, byte[] addr, int ipHdr)
		{
			byte[] array = BuildUdpFake(packet, readLen, ipHdr);
			if (array == null || handle == IntPtr.Zero || handle == new IntPtr(-1))
			{
				return;
			}
			// repeats как в zapret: несколько подделок подряд, чтобы DPI точно принял одну из них
			int reps = UdpFakeRepeats;
			for (int i = 0; i < reps; i++)
			{
				uint writeLen = 0u;
				uint num = (uint)array.Length;
				if (!WinDivertSend(handle, array, num, out writeLen, addr) || writeLen != num)
				{
					LogFirst("udp-unknown:fail", " подделка UDP неизвестного не ушла: код " + Marshal.GetLastWin32Error() + ", written=" + writeLen + "/" + num);
					return;
				}
				Interlocked.Increment(ref _gameFakes);
			}
			uint num2 = DstIp(packet, ipHdr);
			uint num3 = (uint)((packet[ipHdr + 2] << 8) | packet[ipHdr + 3]);
			LogFirst("udp-unknown:" + num2 + ":" + num3, " UDP неизвестного: подделок " + reps + " к цели " + (num2 >> 24) + "." + ((num2 >> 16) & 0xFF) + "." + ((num2 >> 8) & 0xFF) + "." + (num2 & 0xFF) + ":" + num3);
		}    }
}

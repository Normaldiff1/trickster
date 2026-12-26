using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace Trickster
{
	/// <summary>
	/// Настоящая IPv4-фрагментация UDP (приём ipfrag2 в zapret).
	/// DPI собирает дейтаграмму только при последовательных фрагментах; разрезанный
	/// по кратному восьми смещению пакет доезжает до сервера и склеивается там.
	/// Отдельный файл: UDP-ядро (Engine.Udp.cs) только вызывает, вся логика здесь.
	/// </summary>
	internal static partial class TricksterEngine
	{
		private static readonly object FragSync = new object();
		private static volatile bool _fragLoaded;
		private static bool _udpFrag2On;
		private static int _udpFrag2Pos = 8;
		private static int _udpFakeRepeats = 1;

		/// <summary>Включена ли IPv4-фрагментация UDP (ключ UdpFrag2, по умолчанию выкл.).</summary>
		internal static bool UdpFrag2On
		{
			get { LoadFragSettings(); return _udpFrag2On; }
		}

		/// <summary>Позиция разреза в байтах нагрузки; должна быть кратна 8.</summary>
		internal static int UdpFrag2Pos
		{
			get { LoadFragSettings(); return _udpFrag2Pos; }
		}

		/// <summary>Сколько раз повторять подделку для неизвестного UDP (как repeats в zapret).</summary>
		internal static int UdpFakeRepeats
		{
			get { LoadFragSettings(); return _udpFakeRepeats; }
		}

		private static void LoadFragSettings()
		{
			if (_fragLoaded)
			{
				return;
			}
			lock (FragSync)
			{
				if (_fragLoaded)
				{
					return;
				}
				try
				{
					using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Trickster"))
					{
						if (k != null)
						{
							object v = k.GetValue("UdpFrag2");
							if (v != null)
							{
								_udpFrag2On = Convert.ToInt32(v) == 1;
							}
							object p = k.GetValue("UdpFrag2Pos");
							if (p != null)
							{
								int pos = Convert.ToInt32(p);
								if (pos >= 8 && pos <= 512)
								{
									_udpFrag2Pos = pos;
								}
							}
							object r = k.GetValue("UdpFakeRepeats");
							if (r != null)
							{
								int n = Convert.ToInt32(r);
								if (n >= 1 && n <= 10)
								{
									_udpFakeRepeats = n;
								}
							}
						}
					}
				}
				catch
				{
				}
				finally
				{
					_fragLoaded = true;
				}
			}
		}

		/// <summary>Перечитать ключи (после смены настройки в интерфейсе).</summary>
		internal static void ReloadFragSettings()
		{
			lock (FragSync)
			{
				_fragLoaded = false;
			}
			LoadFragSettings();
		}

		private static void WriteBE16(byte[] b, int off, int v)
		{
			b[off] = (byte)(v >> 8);
			b[off + 1] = (byte)v;
		}

		/// <summary>
		/// Разрезать UDP-датаграмму на два настоящих IPv4-фрагмента по смещению cut (кратно 8).
		/// Контрольная сумма UDP считается по целой датаграмме до разрезания; UDP-заголовок есть только в первом фрагменте.
		/// Возвращает false, если разрез невозможен (пакет не тронут вызывающей стороной).
		/// </summary>
		/// <summary>Собрать два IPv4-фрагмента без отправки (используется и в selftest).</summary>
		internal static bool BuildUdpFrag2(byte[] packet, int len, int ipHdr, int cut, out byte[] first, out byte[] second)
		{
			first = null;
			second = null;
			// ipHdr здесь — длина IP-заголовка (заголовок пакета всегда с нуля), как в SendUdpSplit
			if (packet == null || ipHdr < 20 || ipHdr > 60 || ipHdr + 8 >= len || len > 65535 || len > packet.Length)
			{
				return false;
			}
			int payload = len - ipHdr - 8;
			if (cut < 8 || (cut & 7) != 0 || cut >= payload)
			{
				return false;
			}
			int firstLen = ipHdr + 8 + cut;
			int secondLen = ipHdr + payload - cut;
			if (firstLen > 65535 || secondLen <= ipHdr || secondLen > 65535)
			{
				return false;
			}
			byte[] a = new byte[firstLen];
			Buffer.BlockCopy(packet, 0, a, 0, firstLen);
			byte[] b = new byte[secondLen];
			Buffer.BlockCopy(packet, 0, b, 0, ipHdr);
			Buffer.BlockCopy(packet, ipHdr + 8 + cut, b, ipHdr, payload - cut);
			WriteBE16(a, 2, firstLen);
			WriteBE16(b, 2, secondLen);
			int fragA = ((a[6] & 0xFF) << 8) | (a[7] & 0xFF);
			WriteBE16(a, 6, (fragA & 0x1FFF) | 0x2000);   // MF=1, offset=0
			// смещение от начала транспортного заголовка: 8 байт UDP + cut (как ip_frag4 в zapret)
			WriteBE16(b, 6, (cut + 8) / 8);               // MF=0, offset=(8+cut)/8
			a[10] = 0;
			a[11] = 0;
			b[10] = 0;
			b[11] = 0;
			FillIpChecksum(a, ipHdr);
			FillIpChecksum(b, ipHdr);
			first = a;
			second = b;
			return true;
		}
		internal static bool SendUdpFrag2(byte[] packet, uint readLen, byte[] addr, int ipHdr, IntPtr handle, int cut)
		{
			if (packet == null || addr == null || addr.Length < 80 || handle == IntPtr.Zero || handle == new IntPtr(-1))
			{
				return false;
			}
			int len = (int)readLen;
			if (ipHdr < 20 || ipHdr + 8 >= len || len > packet.Length)
			{
				return false;
			}
			int payload = len - ipHdr - 8;
			if (cut < 8 || (cut & 7) != 0 || cut >= payload)
			{
				return false;
			}
			bool sums;
			try
			{
				sums = WinDivertHelperCalcChecksums(packet, (uint)len, addr, 0uL);
			}
			catch
			{
				return false;
			}
			if (!sums)
			{
				return false;
			}
			byte[] a;
			byte[] b;
			if (!BuildUdpFrag2(packet, len, ipHdr, cut, out a, out b))
			{
				return false;
			}
			byte[] waddr = new byte[80];
			Buffer.BlockCopy(addr, 0, waddr, 0, 80);
			bool ok1 = false;
			bool ok2 = false;
			try
			{
				uint written = 0u;
				ok1 = WinDivertSend(handle, a, (uint)a.Length, out written, waddr) && written == (uint)a.Length;
				written = 0u;
				ok2 = ok1 && WinDivertSend(handle, b, (uint)b.Length, out written, waddr) && written == (uint)b.Length;
			}
			catch
			{
				ok1 = false;
			}
			if (!ok1 || !ok2)
			{
				LogFirst("udp-frag2:fail", " IPv4-фрагменты не ушли: код " + Marshal.GetLastWin32Error() + ", первый=" + ok1 + ", второй=" + ok2);
				return false;
			}
			Interlocked.Increment(ref _udpFrags);
			LogFirst("udp-frag2:ok", " UDP разрезан на IPv4-фрагменты по " + cut + " б");
			return true;
		}
	}
}

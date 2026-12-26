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

		private const int PrefetchPerHostMax = 4;

		private const int PrefetchHostBudgetMs = 700;

		private static readonly HashSet<uint> TargetIps = new HashSet<uint>();

		private static long _ipv6Seen;

		private static long _prefetchedIps;

		private static Thread _prefetchThread;

		private static readonly HashSet<uint> IpsetSlash24 = new HashSet<uint>();

		private static readonly List<uint[]> IpsetBroad = new List<uint[]>();

		private static string[] _targets = new string[0];

		public static int PrefetchedTargetIps
		{
			get
			{
				return (int)Interlocked.Read(ref _prefetchedIps);
			}
		}

		public static int TargetCount
		{
			get
			{
				return _targets.Length;
			}
		}

		public static string[] TargetList()
		{
			return (string[])_targets.Clone();
		}

		internal static void LoadIpset(string path)
		{
			lock (IpsetSlash24)
			{
				IpsetSlash24.Clear();
				IpsetBroad.Clear();
			}
			if (string.IsNullOrEmpty(path) || !File.Exists(path))
			{
				return;
			}
			try
			{
				string[] array = File.ReadAllLines(path);
				foreach (string text in array)
				{
					string text2 = text.Trim();
					if (text2.Length == 0 || text2.StartsWith("#"))
					{
						continue;
					}
					int num = text2.IndexOfAny(new char[2] { ' ', '\t' });
					if (num > 0)
					{
						text2 = text2.Substring(0, num);
					}
					int result = 32;
					int num2 = text2.IndexOf('/');
					string text3 = text2;
					if (num2 > 0)
					{
						text3 = text2.Substring(0, num2);
						if (!int.TryParse(text2.Substring(num2 + 1), out result) || result < 1 || result > 32)
						{
							continue;
						}
					}
					string[] array2 = text3.Split('.');
					if (array2.Length != 4)
					{
						continue;
					}
					uint num3 = 0u;
					bool flag = true;
					for (int j = 0; j < 4; j++)
					{
						int result2;
						if (!int.TryParse(array2[j], out result2) || result2 < 0 || result2 > 255)
						{
							flag = false;
							break;
						}
						num3 = (num3 << 8) | (uint)result2;
					}
					if (!flag)
					{
						continue;
					}
					if (result == 24)
					{
						lock (IpsetSlash24)
						{
							IpsetSlash24.Add(num3 >> 8);
						}
						continue;
					}
					uint num4 = (uint)(-1 << 32 - result);
					lock (IpsetSlash24)
					{
						IpsetBroad.Add(new uint[2]
						{
							num3 & num4,
							num4
						});
					}
				}
			}
			catch
			{
			}
		}

		private static readonly HashSet<string> ExcludeHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		internal static void LoadExcludeHosts(string ipsetPath)
		{
			lock (ExcludeHosts)
			{
				ExcludeHosts.Clear();
				if (string.IsNullOrEmpty(ipsetPath)) return;
				string dir = Path.GetDirectoryName(ipsetPath);
				if (string.IsNullOrEmpty(dir)) return;
				foreach (string name in new string[] { "list-exclude.txt", "list-exclude-user.txt" })
				{
					string file = Path.Combine(dir, name);
					if (!File.Exists(file)) continue;
					foreach (string line in File.ReadAllLines(file))
					{
						string v = line.Trim();
						if (v.Length == 0 || v.StartsWith("#")) continue;
						int sp = v.IndexOfAny(new char[] { (char)32, (char)9 });
						if (sp > 0) v = v.Substring(0, sp);
						if (v.StartsWith("^")) v = v.Substring(1);
						if (v.Length > 1) ExcludeHosts.Add(v);
					}
				}
			}
		}

		private static bool IsExcludedHost(string host)
		{
			if (string.IsNullOrEmpty(host)) return false;
			lock (ExcludeHosts)
			{
				foreach (string e in ExcludeHosts)
				{
					if (host.Equals(e, StringComparison.OrdinalIgnoreCase)) return true;
					if (host.EndsWith("." + e, StringComparison.OrdinalIgnoreCase)) return true;
				}
			}
			return false;
		}

		private static bool IsBlockedIp(uint ip)
		{
			lock (IpsetSlash24)
			{
				if (IpsetSlash24.Contains(ip >> 8))
				{
					return true;
				}
				foreach (uint[] item in IpsetBroad)
				{
					if ((ip & item[1]) == item[0])
					{
						return true;
					}
				}
			}
			return false;
		}

		private static uint DstIp(byte[] packet, int ipHdr)
		{
			return (uint)((packet[16] << 24) | (packet[17] << 16) | (packet[18] << 8) | packet[19]);
		}

		internal static bool IsTcpTarget(string host, byte[] packet, int ipHdr)
			{
			if (IsExcludedHost(host))
			{
				return false;
			}
			if (IsTarget(host))
			{
				return true;
			}
			if (packet == null || packet.Length < 20)
			{
				return false;
			}
			if (ipHdr < 20 || ipHdr > packet.Length)
			{
				return false;
			}
			if (packet[0] >> 4 != 4)
			{
				return false;
			}
			int num = (packet[0] & 0xF) * 4;
			if (num < 20 || num != ipHdr)
			{
				return false;
			}
			return IsBlockedIp(DstIp(packet, ipHdr));
		}

		internal static void AddIpsetForTest(uint ip, int bits)
		{
			switch (bits)
			{
			case 24:
				lock (IpsetSlash24)
				{
					IpsetSlash24.Add(ip >> 8);
					break;
				}
			case 1:
			case 2:
			case 3:
			case 4:
			case 5:
			case 6:
			case 7:
			case 8:
			case 9:
			case 10:
			case 11:
			case 12:
			case 13:
			case 14:
			case 15:
			case 16:
			case 17:
			case 18:
			case 19:
			case 20:
			case 21:
			case 22:
			case 23:
			case 25:
			case 26:
			case 27:
			case 28:
			case 29:
			case 30:
			case 31:
			case 32:
			{
				uint num = (uint)(-1 << 32 - bits);
				lock (IpsetSlash24)
				{
					IpsetBroad.Add(new uint[2]
					{
						ip & num,
						num
					});
					break;
				}
			}
			}
		}

		internal static void ClearIpsetForTest()
		{
			lock (IpsetSlash24)
			{
				IpsetSlash24.Clear();
				IpsetBroad.Clear();
			}
		}

		internal static void IpsetSnapshot(out HashSet<uint> slash, out List<uint[]> broad)
		{
			lock (IpsetSlash24)
			{
				slash = new HashSet<uint>(IpsetSlash24);
				broad = new List<uint[]>(IpsetBroad);
			}
		}

		internal static void IpsetRestore(HashSet<uint> slash, List<uint[]> broad)
		{
			lock (IpsetSlash24)
			{
				IpsetSlash24.Clear();
				IpsetBroad.Clear();
				foreach (uint item in slash)
				{
					IpsetSlash24.Add(item);
				}
				foreach (uint[] item2 in broad)
				{
					IpsetBroad.Add(item2);
				}
			}
		}

		private static void NoteTargetIp(byte[] packet, int ipHdr)
		{
			uint item = (uint)((packet[16] << 24) | (packet[17] << 16) | (packet[18] << 8) | packet[19]);
			lock (Sync)
			{
				if (TargetIps.Count < 4096)
				{
					TargetIps.Add(item);
				}
			}
		}

		private static void PrefetchTargetIps(int runId)
		{
			string[] targets = _targets;
			if (targets == null || targets.Length == 0)
			{
				return;
			}
			DateTime dateTime = DateTime.UtcNow.AddSeconds(3.0);
			int num = 0;
			int num2 = 0;
			for (int i = 0; i < targets.Length && Running && Volatile.Read(ref _runId) == runId && !(DateTime.UtcNow > dateTime); i++)
			{
				string host;
				if (!TryResolveHost(targets[i], out host))
				{
					continue;
				}
				try
				{
					int num3 = (int)(dateTime - DateTime.UtcNow).TotalMilliseconds;
					if (num3 <= 0)
					{
						break;
					}
					Task<IPAddress[]> hostAddressesAsync = Dns.GetHostAddressesAsync(host);
					int millisecondsTimeout = ((num3 < 700) ? num3 : 700);
					if (hostAddressesAsync == null || !hostAddressesAsync.Wait(millisecondsTimeout))
					{
						continue;
					}
					if (!Running || Volatile.Read(ref _runId) != runId)
					{
						return;
					}
					IPAddress[] result = hostAddressesAsync.Result;
					if (result == null || result.Length == 0)
					{
						continue;
					}
					num++;
					int num4 = 0;
					for (int j = 0; j < result.Length; j++)
					{
						if (num4 >= 4)
						{
							break;
						}
						if (result[j].AddressFamily != AddressFamily.InterNetwork)
						{
							continue;
						}
						byte[] addressBytes = result[j].GetAddressBytes();
						uint num5 = (uint)((addressBytes[0] << 24) | (addressBytes[1] << 16) | (addressBytes[2] << 8) | addressBytes[3]);
						if (!IsPublicIpv4(num5))
						{
							continue;
						}
						lock (PrefetchLock)
						{
							if (!Running || Volatile.Read(ref _runId) != runId)
							{
								return;
							}
							lock (Sync)
							{
								if (TargetIps.Count < 4096 && TargetIps.Add(num5))
								{
									num2++;
									num4++;
								}
							}
						}
					}
					continue;
				}
				catch
				{
					continue;
				}
			}
			lock (PrefetchLock)
			{
				if (!Running || Volatile.Read(ref _runId) != runId)
				{
					return;
				}
				Interlocked.Exchange(ref _prefetchedIps, num2);
				if (Log == null)
				{
					return;
				}
				try
				{
					Log("Трикстер: целей в IP — " + num2 + " адресов (" + num + " из " + targets.Length + " хостов)");
				}
				catch
				{
				}
			}
		}

		internal static bool IsPublicIpv4(uint ip)
		{
			byte b = (byte)(ip >> 24);
			byte b2 = (byte)(ip >> 16);
			byte b3 = (byte)(ip >> 8);
			byte b4 = (byte)ip;
			if (b == 0 || b == 10 || b == 127 || b >= 224)
			{
				return false;
			}
			if (b == 100 && b2 >= 64 && b2 <= 127)
			{
				return false;
			}
			if (b == 169 && b2 == 254)
			{
				return false;
			}
			if (b == 172 && b2 >= 16 && b2 <= 31)
			{
				return false;
			}
			if (b == 192 && b2 == 168)
			{
				return false;
			}
			if (b == 192 && b2 == 0 && (b3 == 0 || b3 == 2))
			{
				return false;
			}
			if (b == 192 && b2 == 88 && b3 == 99)
			{
				return false;
			}
			if (b == 198 && (b2 == 18 || b2 == 19))
			{
				return false;
			}
			if (b == 198 && b2 == 51 && b3 == 100)
			{
				return false;
			}
			if (b == 203 && b2 == 0 && b3 == 113)
			{
				return false;
			}
			if (b4 == 0 || b4 == byte.MaxValue)
			{
				return false;
			}
			return true;
		}

		internal static bool TryResolveHost(string entry, out string host)
		{
			host = null;
			string text = (entry ?? "").Trim();
			if (text.StartsWith("^"))
			{
				text = text.Substring(1);
			}
			if (text.StartsWith("*."))
			{
				text = text.Substring(2);
			}
			if (text.Length == 0 || text.IndexOf('/') >= 0 || text.IndexOf(':') >= 0)
			{
				return false;
			}
			IPAddress address;
			if (IPAddress.TryParse(text, out address))
			{
				return false;
			}
			host = text;
			return true;
		}

		private static bool IsTarget(string sni)
		{
			if (string.IsNullOrEmpty(sni))
			{
				return false;
			}
			if (sni.Equals("gateway.discord.gg", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}
			if (IsVoiceMediaHost(sni))
			{
				return true;
			}
			string[] targets = _targets;
			foreach (string text in targets)
			{
				if (text.Length != 0)
				{
					if (sni.Equals(text, StringComparison.OrdinalIgnoreCase))
					{
						return true;
					}
					if (sni.EndsWith("." + text, StringComparison.OrdinalIgnoreCase))
					{
						return true;
					}
				}
			}
			return false;
		}
    }
}

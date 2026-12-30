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

		private static string _netKey = "";

		private static int _netVersion;

		internal static readonly object NetSync = new object();

		private static int _netRefreshRunning;

		private static readonly object SsidLock = new object();

		private static long _ssidAt = -1L;

		private static string _ssidText = "";

		public static int DefaultTtl
		{
			get
			{
				return _defaultTtl;
			}
			set
			{
				_defaultTtl = value;
			}
		}

		public static string LocalNet
		{
			get
			{
				return _netKey;
			}
		}

		internal static int NetVersion
		{
			get
			{
				return _netVersion;
			}
		}

		public static int NetHostCount
		{
			get
			{
				lock (StrategyState.Gate)
				{
					return StrategyState.TrickByNetHost.Count;
				}
			}
		}

		private static bool PublishNetKey(string k)
		{
			if (k != null && k.Length > 0 && !k.StartsWith("v2:", StringComparison.Ordinal))
			{
				k = "v2:" + k;
			}
			bool flag;
			lock (NetSync)
			{
				lock (Sync)
				{
					flag = !string.Equals(_netKey, k, StringComparison.Ordinal);
					if (flag)
					{
						_netKey = k;
						_netVersion++;
					}
				}
			}
			return flag;
		}

		private static string NetKey(byte[] packet, int ipHdr)
		{
			return string.Format("{0}.{1}.{2}.0/24", packet[16], packet[17], packet[18]);
		}

		public static string[] SubnetSnapshot()
		{
			lock (Sync)
			{
				List<string> list = new List<string>();
				foreach (KeyValuePair<string, int> item in BySubnet)
				{
					list.Add(item.Key + "=" + item.Value);
				}
				return list.ToArray();
			}
		}

		public static void SetSubnetTtl(string subnet, int ttl)
		{
			lock (Sync)
			{
				BySubnet[subnet] = ttl;
			}
		}

		private static int TtlFor(byte[] packet, int ipHdr)
		{
			string key = string.Format("{0}.{1}.{2}.0/24", packet[16], packet[17], packet[18]);
			lock (Sync)
			{
				int value;
				if (BySubnet.TryGetValue(key, out value))
				{
					return JitterTtl(value);
				}
			}
			return JitterTtl(_defaultTtl);
		}

		public static void RefreshNetKey()
		{
			if (Interlocked.Exchange(ref _netRefreshRunning, 1) == 1)
			{
				return;
			}
			ThreadPool.QueueUserWorkItem((object param0) =>
			{
				try
				{
					string text = NetworkKey();
					if (PublishNetKey(text))
					{
						ResetSsidCache();
						MarkTricksDirty();
						if (Log != null)
						{
							Log("Трикстер: сеть сменилась → " + ((text.Length == 0) ? "не определена" : text) + " (приёмы прежней сети не применяю)");
						}
					}
				}
				catch
				{
				}
				finally
				{
					Interlocked.Exchange(ref _netRefreshRunning, 0);
				}
			});
		}

		internal static string SidPart(string ssid)
		{
			if (ssid == null)
			{
				return "w?";
			}
			if (ssid.Length == 0)
			{
				return "w:";
			}
			string text = ssid.Replace("%", "%25").Replace("|", "%7C").Replace(",", "%2C")
				.Replace(")", "%29");
			return "w:" + text;
		}

		private static string NetworkKey()
		{
			try
			{
				string text = null;
				long num = -1L;
				NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
				foreach (NetworkInterface networkInterface in allNetworkInterfaces)
				{
					if (networkInterface.OperationalStatus != OperationalStatus.Up || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
					{
						continue;
					}
					string text2 = (networkInterface.Name ?? "") + " " + (networkInterface.Description ?? "");
					if (text2.IndexOf("vEthernet", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("VMware", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("VirtualBox", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("TAP-", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("WireGuard", StringComparison.OrdinalIgnoreCase) >= 0 || text2.IndexOf("OpenVPN", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						continue;
					}
					IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
					string text3 = "";
					foreach (GatewayIPAddressInformation gatewayAddress in iPProperties.GatewayAddresses)
					{
						if (gatewayAddress.Address != null)
						{
							string text4 = gatewayAddress.Address.ToString();
							if (!(text4 == "0.0.0.0") && text4.Length != 0)
							{
								text3 = text4;
								break;
							}
						}
					}
					if (text3.Length == 0)
					{
						continue;
					}
					string text5 = "";
					try
					{
						foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
						{
							if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetwork)
							{
								text5 = unicastAddress.Address.ToString();
								break;
							}
						}
					}
					catch
					{
					}
					bool flag = networkInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
					string ssid = WlanSsid(flag);
					string text6 = SidPart(ssid);
					string text7 = text3 + " (" + text2;
					if (text5.Length > 0)
					{
						text7 = text7 + ", " + text5;
					}
					if (text6.Length > 0)
					{
						text7 = text7 + ", " + text6;
					}
					text7 += ")";
					if (flag)
					{
						text = text7;
						break;
					}
					if (networkInterface.Speed > num)
					{
						num = networkInterface.Speed;
						text = text7;
					}
				}
				if (text != null)
				{
					return text;
				}
			}
			catch
			{
			}
			return "";
		}

		private static void ResetSsidCache()
		{
			lock (SsidLock)
			{
				_ssidAt = -1L;
				_ssidText = "";
			}
		}

		private static string WlanSsid(bool wireless)
		{
			if (!wireless)
			{
				return "";
			}
			long ticks = DateTime.UtcNow.Ticks;
			lock (SsidLock)
			{
				if (_ssidAt >= 0)
				{
					double totalSeconds = new TimeSpan(ticks - _ssidAt).TotalSeconds;
					if (_ssidText != null && totalSeconds < 2.0)
					{
						return _ssidText;
					}
					if (_ssidText == null && totalSeconds < 30.0)
					{
						return null;
					}
				}
			}
			string text = "";
			Process process = null;
			try
			{
				ProcessStartInfo processStartInfo = new ProcessStartInfo("netsh", "wlan show interfaces");
				processStartInfo.CreateNoWindow = true;
				processStartInfo.UseShellExecute = false;
				processStartInfo.RedirectStandardOutput = true;
				process = Process.Start(processStartInfo);
				if (process != null)
				{
					Task<string> task = process.StandardOutput.ReadToEndAsync();
					if (!process.WaitForExit(800) || !task.Wait(400))
					{
						try
						{
							process.Kill();
						}
						catch
						{
						}
					}
					else
					{
						string[] array = task.Result.Split(new string[2] { "\r\n", "\n" }, StringSplitOptions.None);
						foreach (string text2 in array)
						{
							int num = text2.IndexOf(':');
							if (num >= 0 && string.Equals(text2.Substring(0, num).Trim(), "SSID", StringComparison.OrdinalIgnoreCase))
							{
								string text3 = text2.Substring(num + 1).Trim();
								if (text3.Length > 0)
								{
									text = text3;
									break;
								}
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
				try
				{
					if (process != null)
					{
						process.Dispose();
					}
				}
				catch
				{
				}
			}
			lock (SsidLock)
			{
				if (text.Length > 0)
				{
					_ssidText = text;
					_ssidAt = DateTime.UtcNow.Ticks;
					return text;
				}
				_ssidText = null;
				_ssidAt = DateTime.UtcNow.Ticks;
				return null;
			}
		}

		internal static void SetNetForTest(string net)
		{
			PublishNetKey(net ?? "");
		}
    }
}

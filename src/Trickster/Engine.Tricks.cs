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

		private const int FailoverAfter = 4;

		private const int FakeFailWindowMinutes = 10;

		private const int OffHoldMinutes = 30;

		private const int TricksEpoch = 3;

		private const int NewTrickFakeRepeats = 2;

		private static readonly Dictionary<string, int> ChSeen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

		private static readonly Dictionary<string, DateTime> ChSeenAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

		private static long _failures;

		private static readonly HashSet<string> FailHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		private static readonly Dictionary<string, DateTime> FakeFailAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

		// цепочка отказов хоста: какие приёмы уже пробовали с последнего успеха или смены сети,
		// чтобы кандидат не возвращал пройденный приём (цикл 15 → 14 → 15 → …)
		private sealed class FailChainState
		{
			public string Net;

			public readonly HashSet<int> Tried = new HashSet<int>();
		}

		private static readonly Dictionary<string, FailChainState> FailChain = new Dictionary<string, FailChainState>(StringComparer.OrdinalIgnoreCase);

		public static string LastFailure = "";

		private static readonly object AppliedLock = new object();

		private static string _appliedHost = "";

		private static int _appliedTrick = -1;

		private static int _appliedVersion;

		private static string _probeHost = "";

		private static int _probeTrick = -1;

		private static int _probePort;

		private static DateTime _probeUntil = DateTime.MinValue;

		private static bool _probeSeen;

		private static string _probeExHost = "";

		private static int _probeExPort;

		private static DateTime _probeExUntil = DateTime.MinValue;

		private static volatile bool TricksDirty;

		private static int _tricksVersion;

		private static string TricksPath
		{
			get
			{
				return Path.Combine(StoreDir, "engine-tricks.txt");
			}
		}

		public static int AppliedVersionNow
		{
			get
			{
				lock (AppliedLock)
				{
					return _appliedVersion;
				}
			}
		}

		public static string LastAppliedHost
		{
			get
			{
				lock (AppliedLock)
				{
					return _appliedHost;
				}
			}
		}

		public static int LastAppliedTrick
		{
			get
			{
				lock (AppliedLock)
				{
					return _appliedTrick;
				}
			}
		}

		internal static string TricksPathForTest
		{
			get
			{
				return TricksPath;
			}
		}

		private static int ProbeTrickFor(string host, int srcPort)
		{
			lock (AppliedLock)
			{
				if (_probeTrick < 0 || _probePort == 0 || srcPort != _probePort)
				{
					return -1;
				}
				if (DateTime.UtcNow > _probeUntil)
				{
					return -1;
				}
				if (!string.Equals(_probeHost, host ?? "", StringComparison.OrdinalIgnoreCase))
				{
					return -1;
				}
				return _probeTrick;
			}
		}

		public static void BeginProbe(string host, int trick, int srcPort)
		{
			lock (AppliedLock)
			{
				_probeHost = host ?? "";
				_probeTrick = trick;
				_probePort = srcPort;
				_probeUntil = DateTime.UtcNow.AddSeconds(30.0);
				_probeSeen = false;
				_probeExHost = host ?? "";
				_probeExPort = srcPort;
				_probeExUntil = DateTime.UtcNow.AddSeconds(30.0);
			}
		}

		public static bool EndProbe()
		{
			lock (AppliedLock)
			{
				bool probeSeen = _probeSeen;
				_probeHost = "";
				_probeTrick = -1;
				_probePort = 0;
				_probeUntil = DateTime.MinValue;
				_probeSeen = false;
				_probeExUntil = DateTime.UtcNow.AddSeconds(60.0);
				return probeSeen;
			}
		}

		private static bool IsProbeFlow(string host, int srcPort)
		{
			if (string.IsNullOrEmpty(host) || srcPort == 0)
			{
				return false;
			}
			lock (AppliedLock)
			{
				DateTime utcNow = DateTime.UtcNow;
				if (_probePort != 0 && _probePort == srcPort && utcNow <= _probeUntil && string.Equals(_probeHost, host, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
				if (_probeExPort != 0 && _probeExPort == srcPort && utcNow <= _probeExUntil && string.Equals(_probeExHost, host, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
				return false;
			}
		}

		private static void NoteApplied(string host, int trick, int srcPort)
		{
			lock (AppliedLock)
			{
				_appliedHost = host ?? "";
				_appliedTrick = trick;
				_appliedVersion++;
				if (_probePort != 0 && srcPort == _probePort && _probeTrick == trick && DateTime.UtcNow <= _probeUntil && string.Equals(_probeHost, host ?? "", StringComparison.OrdinalIgnoreCase))
				{
					_probeSeen = true;
				}
			}
		}

		private static int SrcPort(byte[] packet, int tcpOff)
		{
			return (packet[tcpOff] << 8) | packet[tcpOff + 1];
		}

		public static string TrickName(int t)
		{
			if (t == 1)
			{
				return "fake";
			}
			if (t == 2)
			{
				return "без приёма";
			}
			if (t == 3)
			{
				return "fake+multisplit+seqovl";
			}
			if (t == 4)
			{
				return "multisplit+seqovl";
			}
			if (t == 5)
			{
				return "fake+multidisorder";
			}
			if (t == 6)
			{
				return "fake+fakedsplit";
			}
			if (t == 7)
			{
				return "fake+multidisorder (без badseq)";
			}
			if (t == 8)
			{
				return "multidisorder";
			}
			if (t == 9)
			{
				return "fakedsplit (tls mod)";
			}
			if (t == 10)
			{
				return "hostfakesplit (обратный)";
			}
			if (t == 11)
			{
				return "split-pos 1, midsld, midsld+2";
			}
			if (t == 12)
			{
				return "sabotage (эксперимент)";
			}
			if (t == 13)
			{
				return "fake+multidisorder (длинный сплит)";
			}
			if (t == 14)
			{
				return "fake (www.google.com) + multidisorder";
			}
			if (t == 15)
			{
				return "fake (www.google.com) + multisplit (seqovl)";
			}
			if (t == 16)
			{
				return "hostfakesplit (середина хоста)";
			}
			if (t >= 100)
			{
				CustomStrategy customStrategy = CustomStrategies.Get(t);
				if (customStrategy == null)
				{
					return "своя #" + t;
				}
				return "своя #" + t + " (резать " + customStrategy.Cuts + ((customStrategy.Ovl > 0) ? (", ovl " + customStrategy.Ovl) : "") + ((customStrategy.Ttl > 0) ? (", ttl " + customStrategy.Ttl) : "") + ((customStrategy.Fool != 0) ? (", fool " + customStrategy.Fool) : "") + (customStrategy.Reverse ? ", обратно" : "") + ")";
			}
			return "hostfakesplit";
		}

		public static CustomStrategy[] GenerateCustoms(int max)
		{
			return CustomStrategies.Generate(max).ToArray();
		}

		/// <summary>Только непроверенные свои стратегии — для разведки новых приёмов на хосте, который уже открывается.</summary>
		public static CustomStrategy[] GenerateFreshCustoms(int max)
		{
			return CustomStrategies.Generate(max, true).ToArray();
		}

		/// <summary>Какие свои стратегии пробовать в фоновой разведке хоста. Готовый приём сработал — только
		/// свежие формы (подтверждённые уже доказали себя). Ни один готовый не подошёл — сначала подтверждённые
		/// свои (хост может открываться именно ими), затем свежие: готовые приёмы могли просто не подойти.
		/// Записывать ли отказ проваленной формы — решает вызывающий: отказ значим только на доказанно
		/// достижимом хосте (готовый приём сработал или подтверждённая своя прошла пробу).</summary>
		public static CustomStrategy[] ShadowCandidates(bool builtInWorked, int max)
		{
			List<CustomStrategy> res = new List<CustomStrategy>();
			if (!builtInWorked)
			{
				foreach (CustomStrategy v in GenerateCustoms(max))
				{
					if (v.Verified) res.Add(v);
				}
			}
			res.AddRange(GenerateFreshCustoms(max));
			return res.ToArray();
		}

		/// <summary>Подтверждённые свои стратегии для автоподбора (см. CustomStrategies.VerifiedIds).</summary>
		public static int[] VerifiedCustomIds()
		{
			return CustomStrategies.VerifiedIds();
		}

		/// <summary>Свои-кандидаты автоподбора для хоста: подтверждённые на нём, затем на других хостах его семьи (см. CustomStrategies.AutoTuneCustomIds).</summary>
		public static int[] AutoTuneCustomIds(string host)
		{
			return CustomStrategies.AutoTuneCustomIds(host);
		}

		public static string[] TrickSnapshot()
		{
			return TrickSnapshot(false);
		}

		// includeZero: вернуть и hostfakesplit (приём 0) — он хранится в картах как значение 0 и в обычном снимке скрыт.
		public static string[] TrickSnapshot(bool includeZero)
		{
			List<string> list = new List<string>();
			lock (Sync)
			{
				foreach (KeyValuePair<string, int> item in TrickByHost)
				{
					if (includeZero || item.Value != 0)
					{
						list.Add("приём: " + item.Key + " → " + TrickName(item.Value));
					}
				}
				foreach (KeyValuePair<string, int> item2 in TrickByNet)
				{
					if (includeZero || item2.Value != 0)
					{
						list.Add("подсеть: " + item2.Key + " → " + TrickName(item2.Value));
					}
				}
				foreach (KeyValuePair<string, int> item3 in TrickByNetHost)
				{
					list.Add("сеть+хост: " + item3.Key.Replace("|", " → ") + " = " + TrickName(item3.Value));
				}
			}
			return list.ToArray();
		}

		private static bool IsDiscordFamily(string host)
		{
			if (string.IsNullOrEmpty(host))
			{
				return false;
			}
			string text = host.ToLowerInvariant();
			if (!(text == "discord.com") && !text.EndsWith(".discord.com") && !(text == "discord.gg") && !text.EndsWith(".discord.gg") && !(text == "discordapp.com") && !text.EndsWith(".discordapp.com") && !(text == "discordapp.net") && !text.EndsWith(".discordapp.net"))
			{
				return text == "discord.media" || text.EndsWith(".discord.media");
			}
			return true;
		}

		internal static void ReloadTricksForTest()
		{
			LoadTricks();
		}

		private static void LoadTricks()
		{
			lock (Sync)
			{
				TrickByHost.Clear();
				TrickByNet.Clear();
				TrickByNetHost.Clear();
				NetHostKnown.Clear();
				TrickStamp.Clear();
			}
			try
			{
				if (!File.Exists(TricksPath))
				{
					return;
				}
				int num = 0;
				bool flag = false;
				int num2 = 0;
				string[] array = File.ReadAllLines(TricksPath);
				foreach (string text in array)
				{
					string text2 = text.Trim();
					if (text2.StartsWith("# epoch:"))
					{
						int result;
						if (int.TryParse(text2.Substring(8).Trim(), out result))
						{
							num = result;
						}
					}
					else
					{
						if (text2.Length == 0 || text2.StartsWith("#"))
						{
							continue;
						}
						string[] array2 = text2.Split('|');
						if (array2[0] == "net-host")
						{
							if (array2.Length < 5 || array2[1].Length == 0 || array2[2].Length == 0)
							{
								continue;
							}
							if (!array2[1].StartsWith("v2:", StringComparison.Ordinal))
							{
								num2++;
							}
							else if (IsVoiceMediaHost(array2[2]))
							{
								flag = true;
							}
							else
							{
								int result2;
								if (!int.TryParse(array2[3], out result2) || result2 < 0 || (result2 > TrickMaxBuilt && (result2 < 100 || !CustomStrategies.Exists(result2))))
								{
									continue;
								}
								if (num < TricksEpoch && IsDiscordFamily(array2[2]) && result2 != 0)
								{
									// старые записи Discord (эпоха < 3): прежний дефолт 4/3/1 и пробы без проверки тела — сбрасываем
									flag = true;
									continue;
								}
								DateTime result3 = DateTime.MinValue;
								bool flag2 = DateTime.TryParse(array2[4], out result3);
								if ((result2 == 2 && !flag2) || (flag2 && (DateTime.Now - result3).TotalDays > 7.0) || (result2 == 2 && flag2 && (DateTime.Now - result3).TotalHours > 6.0))
								{
									continue;
								}
								lock (Sync)
								{
									TrickByNetHost[array2[1] + "|" + array2[2]] = result2;
									NetHostKnown.Add(array2[2]);
									if (flag2)
									{
										TrickStamp["nh|" + array2[1] + "|" + array2[2]] = result3;
									}
								}
							}
						}
						else
						{
							int result4;
							if (array2.Length < 3 || !int.TryParse(array2[2], out result4) || result4 < 0 || (result4 > TrickMaxBuilt && (result4 < 100 || !CustomStrategies.Exists(result4))))
							{
								continue;
							}
							if (array2[0] == "host" && IsVoiceMediaHost(array2[1]))
							{
								flag = true;
								continue;
							}
							if (num < TricksEpoch && array2[0] == "host" && IsDiscordFamily(array2[1]) && result4 != 0)
							{
								// старые записи Discord (эпоха < 3): прежний дефолт 4/3/1 и пробы без проверки тела — сбрасываем
								flag = true;
								continue;
							}
							DateTime result5 = DateTime.MinValue;
							bool flag3 = array2.Length >= 4 && DateTime.TryParse(array2[3], out result5);
							if ((result4 == 2 && flag3 && (DateTime.Now - result5).TotalHours > 6.0) || (result4 == 2 && !flag3) || (flag3 && (DateTime.Now - result5).TotalDays > 7.0))
							{
								continue;
							}
							if (num >= TricksEpoch - 1 || !(array2[0] == "host") || !IsDiscordFamily(array2[1]) || (result4 != 1 && result4 != 2))
							{
								lock (Sync)
								{
									if (array2[0] == "host" && array2[1].Length > 0)
									{
										TrickByHost[array2[1]] = result4;
										if (flag3)
										{
											TrickStamp["host|" + array2[1]] = result5;
										}
									}
									else if (array2[0] == "net" && array2[1].Length > 0)
									{
										TrickByNet[array2[1]] = result4;
										if (flag3)
										{
											TrickStamp["net|" + array2[1]] = result5;
										}
									}
								}
							}
							else
							{
								flag = true;
							}
						}
					}
				}
				if (num < 2)
				{
					SaveTricks();
				}
				else if (flag)
				{
					SaveTricks();
				}
				if (num2 > 0)
				{
					LogFirst("matrix:legacy", " матрица сеть+хост: пропущено " + num2 + " записей старого формата (до 2.29.1) — приёмы переучим");
				}
			}
			catch
			{
			}
			lock (Sync)
			{
				RebuildKnownLocked();
			}
		}

		/// <summary>Забыть выученные приёмы (по хостам, подсетям и сеть+хост), чтобы движок
		/// подобрал их заново. Возвращает число удалённых записей.</summary>
		internal static int ResetLearnedTricks()
		{
			int count;
			lock (Sync)
			{
				count = TrickByHost.Count + TrickByNet.Count + TrickByNetHost.Count;
				TrickByHost.Clear();
				TrickByNet.Clear();
				TrickByNetHost.Clear();
				NetHostKnown.Clear();
				TrickStamp.Clear();
				FailHosts.Clear();
				FakeFailAt.Clear();
				FailChain.Clear();
				_tricksVersion++;
			}
			SaveTricks();
			Log("Трикстер: выученные приёмы сброшены (" + count + " записей)");
			return count;
		}

		private static void MarkTricksDirty()
		{
			lock (Sync)
			{
				TricksDirty = true;
				_tricksVersion++;
			}
		}

		public static void FlushTricksIfDirty()
		{
			if (TricksDirty)
			{
				SaveTricks();
			}
		}

		private static bool SaveTricks()
		{
			lock (SaveSync)
			{
				try
				{
					Directory.CreateDirectory(StoreDir);
					StringBuilder stringBuilder = new StringBuilder();
					stringBuilder.AppendLine("# приём по хосту/подсети/сети+хосту: host|<sni>|… ; net|</24>|… ; net-host|<сеть>|<sni>|<приём>|<дата>");
					stringBuilder.AppendLine("# epoch: " + TricksEpoch);
					int tricksVersion;
					lock (Sync)
					{
						tricksVersion = _tricksVersion;
						foreach (KeyValuePair<string, int> item in TrickByHost)
						{
							stringBuilder.AppendLine("host|" + item.Key + "|" + item.Value + "|" + StampOf("host|" + item.Key));
						}
						foreach (KeyValuePair<string, int> item2 in TrickByNet)
						{
							stringBuilder.AppendLine("net|" + item2.Key + "|" + item2.Value + "|" + StampOf("net|" + item2.Key));
						}
						foreach (KeyValuePair<string, int> item3 in TrickByNetHost)
						{
							int num = item3.Key.IndexOf('|');
							if (num > 0)
							{
								string text = item3.Key.Substring(0, num);
								string text2 = item3.Key.Substring(num + 1);
								if (text.Length != 0 && text2.Length != 0)
								{
									stringBuilder.AppendLine("net-host|" + text + "|" + text2 + "|" + item3.Value + "|" + StampOf("nh|" + item3.Key));
								}
							}
						}
					}
					WriteTricksAtomic(TricksPath, stringBuilder.ToString());
					lock (Sync)
					{
						if (_tricksVersion == tricksVersion)
						{
							TricksDirty = false;
						}
					}
					return true;
				}
				catch
				{
					return false;
				}
			}
		}

		private static void WriteTricksAtomic(string path, string text)
		{
			string text2 = path + ".tmp";
			File.WriteAllText(text2, text, new UTF8Encoding(false));
			if (File.Exists(path))
			{
				string text3 = path + ".bak";
				try
				{
					if (File.Exists(text3))
					{
						File.Delete(text3);
					}
				}
				catch
				{
				}
				File.Replace(text2, path, text3);
			}
			else
			{
				File.Move(text2, path);
			}
		}

		public static void ForgetHostTrick(string host)
		{
			if (string.IsNullOrEmpty(host))
			{
				return;
			}
			lock (Sync)
			{
				List<string> list = null;
				foreach (KeyValuePair<string, int> item in TrickByNetHost)
				{
					int num = item.Key.IndexOf('|');
					if (num >= 0 && string.Equals(HostOfKey(item.Key), host, StringComparison.OrdinalIgnoreCase))
					{
						if (list == null)
						{
							list = new List<string>();
						}
						list.Add(item.Key);
					}
				}
				if (list != null)
				{
					foreach (string item2 in list)
					{
						TrickByNetHost.Remove(item2);
						TrickStamp.Remove("nh|" + item2);
					}
				}
				NetHostKnown.Remove(host);
				TrickByHost.Remove(host);
				TrickStamp.Remove("host|" + host);
			}
			SaveTricks();
		}

		private static string EncField(string s)
		{
			if (string.IsNullOrEmpty(s))
			{
				return "";
			}
			return s.Replace("%", "%25").Replace("|", "%7C");
		}

		private static string DecField(string s)
		{
			if (string.IsNullOrEmpty(s))
			{
				return "";
			}
			return s.Replace("%7C", "|").Replace("%25", "%");
		}

		private static string NetHostKey(string net, string host)
		{
			return EncField(net ?? "") + "|" + EncField(host ?? "");
		}

		private static string NetOfKey(string key)
		{
			int num = ((key == null) ? (-1) : key.IndexOf('|'));
			if (num > 0)
			{
				return DecField(key.Substring(0, num));
			}
			return "";
		}

		private static string HostOfKey(string key)
		{
			int num = ((key == null) ? (-1) : key.IndexOf('|'));
			if (num >= 0)
			{
				return DecField(key.Substring(num + 1));
			}
			return key ?? "";
		}

		private static string StampOf(string key)
		{
			DateTime value;
			if (TrickStamp.TryGetValue(key, out value))
			{
				return value.ToString("yyyy-MM-dd HH:mm");
			}
			return DateTime.Now.ToString("yyyy-MM-dd HH:mm");
		}

		private static int NormalizeTrick(int t)
		{
			if (t >= 100)
			{
				return t;
			}
			if (t == 7)
			{
				return 1;
			}
			if (!AllModesEnabled && t >= 8 && t <= TrickMaxBuilt)
			{
				return 1;
			}
			if (t < 0 || t > TrickMaxBuilt)
			{
				return 1;
			}
			return t;
		}

		private static int TrickFor(string sni, byte[] packet, int ipHdr)
		{
			string text = NetKey(packet, ipHdr);
			bool flag = false;
			lock (Sync)
			{
				string text2 = NetHostKey(LocalNet, sni ?? "");
				int value;
				if (sni != null && TrickByNetHost.TryGetValue(text2, out value))
				{
					if (!OffExpiredLocked("nh|" + text2, value))
					{
						return NormalizeTrick(value);
					}
					flag = true;
				}
				if (sni != null && NetHostKnown.Contains(sni))
				{
					FakeFailAt.Remove(sni);
					return NormalizeTrick(DefaultTrickFor(sni));
				}
				if (sni != null && TrickByHost.TryGetValue(sni, out value))
				{
					if (!OffExpiredLocked("host|" + sni, value))
					{
						return NormalizeTrick(value);
					}
					flag = true;
				}
				if (!IsDiscordFamily(sni) && TrickByNet.TryGetValue(text, out value) && !OffExpiredLocked("net|" + text, value))
				{
					return NormalizeTrick(value);
				}
				if (flag)
				{
					FakeFailAt.Remove(sni);
				}
			}
			return NormalizeTrick(DefaultTrickFor(sni));
		}

		private static bool OffExpiredLocked(string stampKey, int t)
		{
			if (t != 2)
			{
				return false;
			}
			DateTime value;
			if (!TrickStamp.TryGetValue(stampKey, out value))
			{
				return true;
			}
			return IsOffExpired(value, DateTime.Now, 30);
		}

		public static void DropExpiredOff()
		{
			bool flag = false;
			lock (Sync)
			{
				List<string> list = null;
				foreach (KeyValuePair<string, int> item in TrickByHost)
				{
					if (item.Value == 2 && OffExpiredLocked("host|" + item.Key, item.Value))
					{
						if (list == null)
						{
							list = new List<string>();
						}
						list.Add(item.Key);
					}
				}
				if (list != null)
				{
					foreach (string item2 in list)
					{
						TrickByHost.Remove(item2);
						TrickStamp.Remove("host|" + item2);
						FakeFailAt.Remove(item2);
					}
					flag = true;
				}
				List<string> list2 = null;
				foreach (KeyValuePair<string, int> item3 in TrickByNetHost)
				{
					if (item3.Value == 2 && OffExpiredLocked("nh|" + item3.Key, item3.Value))
					{
						if (list2 == null)
						{
							list2 = new List<string>();
						}
						list2.Add(item3.Key);
					}
				}
				if (list2 != null)
				{
					foreach (string item4 in list2)
					{
						TrickByNetHost.Remove(item4);
						TrickStamp.Remove("nh|" + item4);
					}
					flag = true;
				}
				List<string> list3 = null;
				foreach (KeyValuePair<string, int> item5 in TrickByNet)
				{
					if (item5.Value == 2 && OffExpiredLocked("net|" + item5.Key, item5.Value))
					{
						if (list3 == null)
						{
							list3 = new List<string>();
						}
						list3.Add(item5.Key);
					}
				}
				if (list3 != null)
				{
					foreach (string item6 in list3)
					{
						TrickByNet.Remove(item6);
						TrickStamp.Remove("net|" + item6);
					}
					flag = true;
				}
				if (flag)
				{
					RebuildKnownLocked();
				}
			}
			if (flag)
			{
				SaveTricks();
			}
		}

		public static int ClearOffRecords()
		{
			int num = 0;
			bool flag = false;
			lock (Sync)
			{
				List<string> list = null;
				foreach (KeyValuePair<string, int> item in TrickByHost)
				{
					if (item.Value == 2)
					{
						if (list == null)
						{
							list = new List<string>();
						}
						list.Add(item.Key);
					}
				}
				if (list != null)
				{
					foreach (string item2 in list)
					{
						TrickByHost.Remove(item2);
						TrickStamp.Remove("host|" + item2);
						FakeFailAt.Remove(item2);
					}
					num += list.Count;
					flag = true;
				}
				List<string> list2 = null;
				foreach (KeyValuePair<string, int> item3 in TrickByNetHost)
				{
					if (item3.Value == 2)
					{
						if (list2 == null)
						{
							list2 = new List<string>();
						}
						list2.Add(item3.Key);
					}
				}
				if (list2 != null)
				{
					foreach (string item4 in list2)
					{
						item4.IndexOf('|');
						FakeFailAt.Remove(HostOfKey(item4));
						TrickByNetHost.Remove(item4);
						TrickStamp.Remove("nh|" + item4);
					}
					num += list2.Count;
					flag = true;
				}
				List<string> list3 = null;
				foreach (KeyValuePair<string, int> item5 in TrickByNet)
				{
					if (item5.Value == 2)
					{
						if (list3 == null)
						{
							list3 = new List<string>();
						}
						list3.Add(item5.Key);
					}
				}
				if (list3 != null)
				{
					foreach (string item6 in list3)
					{
						TrickByNet.Remove(item6);
						TrickStamp.Remove("net|" + item6);
					}
					num += list3.Count;
					flag = true;
				}
				if (flag)
				{
					RebuildKnownLocked();
				}
			}
			if (flag)
			{
				SaveTricks();
			}
			return num;
		}

		internal static bool IsCountedFailure(int cur, int next)
		{
			if (cur == next)
			{
				return cur == 1;
			}
			return false;
		}

		// hostfakesplit (0) — приём по умолчанию для всех хостов, включая голос/демонстрацию Discord (*.discord.media).
		// ALT6/ALT12 (4/3) на Discord-хостах проходят рукопожатие, но TSPU душит поток после заголовков:
		// на discord.com это шлюз и апдейтер (20.12.2026), на голосовых finland*.discord.media — обрыв WebSocket
		// 1006/4801 после READY (28.12.2026), а hostfakesplit держит поток. Порядок перебора тоже с 0.
		// Голосовым хостам по-прежнему можно задать приём 1..6 вручную через VoiceTrick.
		private static int DefaultTrickFor(string sni)
		{
			return 0;
		}

		private static void NoteClientHello(string sni, byte[] packet, int ipHdr, int tcpHdr, uint seq)
		{
			if (Calibrating)
			{
				return;
			}
			int num = (packet[ipHdr] << 8) | packet[ipHdr + 1];
			if (IsProbeFlow(sni, num))
			{
				return;
			}
			string key = sni + "|" + num + "|" + seq;
			Interlocked.Increment(ref _diagClientHelloSeen);
			bool flag = true;
			int value;
			lock (Sync)
			{
				if (!ChSeen.TryGetValue(key, out value))
				{
					value = 0;
				}
				DateTime value2;
				if (ChSeenAt.TryGetValue(key, out value2) && (DateTime.UtcNow - value2).TotalMilliseconds < 700.0)
				{
					flag = false;
				}
				value++;
				ChSeen[key] = value;
				ChSeenAt[key] = DateTime.UtcNow;
				if (value > 1 && flag)
				{
					Interlocked.Increment(ref _diagClientHelloRetries);
				}
				if (ChSeen.Count > 4096)
				{
					ChSeen.Clear();
					ChSeenAt.Clear();
				}
			}
			if (value >= 4 && flag)
			{
				Failover(sni);
			}
		}

		// порядок перебора: по умолчанию hostfakesplit (0), дальше остальные приёмы, «без обхода» — последним
		// 7 (fake+multidisorder без badseq) в порядке нет — реализации нет
		// 16 (hostfakesplit середины хоста) в автопереборе не участвует: 24.12.2026 на рабочем DPI он стабильно
		// не проходил TLS (rr7/rr1 — FAIL ~9 с), после чего движок всё равно уходил на следующие приёмы.
		// Реализация и уже выученные записи с 16 сохранены; после отказа такой записи перебор начнётся с 0.
		private static readonly int[] TrickOrderBase = new int[] { 0, 1, 3, 4, 5, 6 };

		private static readonly int[] TrickOrderAll = new int[] { 0, 1, 3, 4, 5, 6, 8, 9, 10, 11, 13, 14, 15 };

		private static readonly int[] TrickOrderSabotage = new int[] { 0, 1, 3, 4, 5, 6, 8, 9, 10, 11, 13, 14, 15, 12 };

		internal static int NextTrickAfterFail(int cur, bool failedAtFakeBefore, bool hasMultiPattern, bool hasGooglePattern)
		{
			if (cur == 2)
			{
				return 2;
			}
			if (cur == 1 && failedAtFakeBefore)
			{
				return 2;
			}
			int[] array = (AllModesEnabled ? (SabotageAllowed ? TrickOrderSabotage : TrickOrderAll) : TrickOrderBase);
			int num = Array.IndexOf(array, cur);
			if (num < 0)
			{
				return array[0];
			}
			for (int i = num + 1; i < array.Length; i++)
			{
				if ((!hasMultiPattern && array[i] == 3) || (!hasGooglePattern && array[i] == 4))
				{
					continue;
				}
				return array[i];
			}
			return 2;
		}

		internal static bool IsSecondFakeFail(DateTime? prev, DateTime now, int windowMinutes)
		{
			if (prev.HasValue)
			{
				return (now - prev.Value).TotalMinutes >= (double)windowMinutes;
			}
			return false;
		}

		internal static bool IsOffExpired(DateTime stamp, DateTime now, int minutes)
		{
			return (now - stamp).TotalMinutes >= (double)minutes;
		}

		private static int NextUntriedTrick(int cur, bool failedAtFakeBefore, bool hasMultiPattern, bool hasGooglePattern, int[] tried)
		{
			int num = cur;
			for (int i = 0; i < 32; i++)
			{
				int next = NextTrickAfterFail(num, (num == cur) ? failedAtFakeBefore : false, hasMultiPattern, hasGooglePattern);
				// «остаться на текущем» — это не переход, пройденным приём не считается
				if (next == num)
				{
					return next;
				}
				if (next == 2 || Array.IndexOf(tried, next) < 0)
				{
					return next;
				}
				num = next;
			}
			return 2;
		}

		private static void Failover(string sni)
		{
			if (IsVoiceMediaHost(sni))
			{
				return;
			}
			NoteHostFail(sni);
			string localNet = LocalNet;
			if (localNet.Length == 0)
			{
				return;
			}
			int num = TrickOrDefault(sni, localNet);
			if (num == 2)
			{
				return;
			}
			bool flag = false;
			bool failedAtFakeBefore = false;
			lock (Sync)
			{
				if (num == 1)
				{
					if (FailHosts.Count > 255)
					{
						FailHosts.Clear();
						FakeFailAt.Clear();
					}
					flag = FailHosts.Add(sni);
					DateTime now = DateTime.Now;
					DateTime value;
					failedAtFakeBefore = IsSecondFakeFail(FakeFailAt.TryGetValue(sni, out value) ? new DateTime?(value) : ((DateTime?)null), now, 10);
					FakeFailAt[sni] = now;
					if (FakeFailAt.Count > 256)
					{
						FakeFailAt.Clear();
					}
				}
			}
			bool hasMultiPattern = _multiPattern != null && _multiPattern.Length > 0;
			int[] tried;
			lock (Sync)
			{
				if (FailChain.Count > 512)
				{
					FailChain.Clear();
				}
				FailChainState chain;
				if (!FailChain.TryGetValue(sni, out chain) || !string.Equals(chain.Net, localNet, StringComparison.Ordinal))
				{
					chain = new FailChainState();
					chain.Net = localNet;
					FailChain[sni] = chain;
				}
				chain.Tried.Add(num);
				tried = new int[chain.Tried.Count];
				chain.Tried.CopyTo(tried);
			}
			int num2 = NextUntriedTrick(num, failedAtFakeBefore, hasMultiPattern, _googlePattern != null && _googlePattern.Length > 0, tried);
			int num3 = CandidateAfterFail(sni, num, tried);
			int waveTrick = WaveTrick(num);
			if (waveTrick != num && Array.IndexOf(tried, waveTrick) < 0)
			{
				num2 = waveTrick;
			}
			// подтверждённая на этом хосте в этой сети своя стратегия — раньше оставшихся
			// встроенных приёмов и раньше волны: она уже проверена здесь, а не гипотеза;
			// действует и при num2 == 2 (встроенные исчерпаны или fake не помог дважды)
			int preferredOwn = PreferredOwnCandidate(sni, num, tried);
			if (preferredOwn >= 0)
			{
				num2 = preferredOwn;
			}
			else if (num2 == 2 && num3 >= 0)
			{
				num2 = num3;
			}
			if (num2 == 2)
			{
				lock (Sync)
				{
					FailChain.Remove(sni);
				}
				if (flag)
				{
					LastFailure = sni;
					Interlocked.Increment(ref _failures);
				}
				if (CommitLearn(sni, 2, localNet) && Log != null)
				{
					Log("Трикстер: " + sni + " — fake не помог дважды, хост без обхода (" + 30 + " мин, потом проверю снова)");
				}
				return;
			}
			if (num2 == num)
			{
				if (IsCountedFailure(num, num2) && flag)
				{
					LastFailure = sni;
					Interlocked.Increment(ref _failures);
				}
				if (num3 < 0)
				{
					return;
				}
				num2 = num3;
			}
			string text = TrickName(num);
			if (CommitLearn(sni, num2, localNet))
			{
				lock (Sync)
				{
					FailChainState done;
					if (FailChain.TryGetValue(sni, out done))
					{
						done.Tried.Add(num2);
					}
				}
				if (Log != null)
				{
					Log("Трикстер: " + sni + " не пробилось " + text + " → переключаюсь на " + TrickName(num2) + " (запомнил за хостом)");
				}
			}
		}

		internal static bool CommitLearnForTest(string sni, int trick, string net)
		{
			return CommitLearn(sni, trick, net);
		}

		/// <summary>Подтвердить активную свою стратегию (id &gt;= 100) после двух успешных фоновых проб:
		/// тот же SetResult, что и в основном цикле своих стратегий. Для встроенных приёмов (id &lt; 100)
		/// подтверждать нечего — true. Сеть должна совпадать с той, для которой шла проба, а версия сети
		/// проверяется внутри SetResult. Вынесено из ShadowLearnTick, чтобы проверялось selftest'ом.</summary>
		internal static bool ConfirmOwnForHost(int id, string host, string netAtStart, int netVer)
		{
			if (id < 100)
			{
				return true;
			}
			if (!string.Equals(LocalNet, netAtStart, StringComparison.Ordinal))
			{
				return false;
			}
			if (!CustomStrategies.SetResult(id, host, true, netVer))
			{
				return false;
			}
			// успех снимает прежние отметки отказа в этой сети и на этом хосте (ревью DeepSeek 28.12.2026):
			// иначе Verified=true, но IsVerifiedUsable/CurrentUsable/AutoTuneCustomIds стратегию не видят.
			// Если снять отметки не удалось (не записался tried), успехом не считаем (NIT DeepSeek): запись
			// подтверждена, но для пула стратегия по-прежнему непригодна — пусть фон скажет об ошибке.
			return CustomStrategies.ClearFailMarks(id, host, netAtStart);
		}

		/// <summary>Итог проверки текущего приёма в фоновом проходе (ShadowLearnTick): после двух успешных
		/// проб found = current; активная своя (id &gt;= 100) подтверждается (ConfirmOwnForHost), при сбое
		/// found сбрасывается, customId не выставляется. status: 0 — штатно; 1 — сеть сменилась, проход
		/// прервать (return); 2 — сеть сменилась, результат не записан (warn); 3 — сохранить не удалось
		/// (warn). Вынесено из ShadowLearnTick, чтобы проверялось selftest'ом (ревью DeepSeek 28.12.2026).</summary>
		internal static int ResolveCurrentProbe(int current, string host, string netAtStart, int netVer, out int customId, out int found)
		{
			customId = -1;
			found = current;
			if (current < 100)
			{
				return 0;
			}
			if (!string.Equals(LocalNet, netAtStart, StringComparison.Ordinal))
			{
				found = -1;
				return 1;
			}
			if (ConfirmOwnForHost(current, host, netAtStart, netVer))
			{
				customId = current;
				return 0;
			}
			found = -1;
			return NetVersion != netVer ? 2 : 3;
		}

		internal static void FlushTricksForTest()
		{
			FlushTricksIfDirty();
		}

		private static bool CommitLearn(string sni, int trick, string expectedNet)
		{
			lock (Sync)
			{
				if (!string.Equals(LocalNet, expectedNet, StringComparison.Ordinal))
				{
					return false;
				}
				TrickByHost[sni] = trick;
				NetHostKnown.Add(sni);
				string text = NetHostKey(expectedNet, sni);
				TrickByNetHost[text] = trick;
				TrickStamp["nh|" + text] = DateTime.Now;
				TrickStamp["host|" + sni] = DateTime.Now;
				ChSeen.Clear();
				ChSeenAt.Clear();
			}
			MarkTricksDirty();
			return true;
		}

		private static int CandidateAfterFail(string sni, int cur, int[] tried = null)
		{
			try
			{
				int[] array = ShadowLearn.CandidatesFor(sni, LocalNet);
				foreach (int num in array)
				{
					if (num != cur && (tried == null || Array.IndexOf(tried, num) < 0))
					{
						if (num >= 0 && num <= 6)
						{
							return num;
						}
						// расширенные приёмы 13..15 (есть и в обычном пути ApplySni, и в склейке ClientHello) —
						// только при «Все режимы»: иначе NormalizeTrick сведёт их к fake;
						// 8..11 и 16 кандидатами не берутся, 12 — экспериментальный sabotage
						if (num >= 13 && num <= 15 && AllModesEnabled)
						{
							return num;
						}
						if (num >= 100)
						{
							CustomStrategy own = CustomStrategies.Get(num);
							if (own != null && !CustomStrategies.IsFailed(own.Signature))
							{
								return num;
							}
						}
					}
				}
				// своих кандидатов у хоста нет или они исчерпаны (edge-хосты googlevideo.com и т.п.) —
				// после встроенных приёмов пробуем подтверждённые свои стратегии того же базового домена
				int[] family = CustomStrategies.VerifiedFamilyIds(sni);
				foreach (int num in family)
				{
					if (num == cur || (tried != null && Array.IndexOf(tried, num) >= 0))
					{
						continue;
					}
					if (CustomStrategies.IsVerifiedUsable(num))
					{
						return num;
					}
				}
			}
			catch
			{
			}
			return -1;
		}

		/// <summary>Подтверждённая своя стратегия для хоста в этой сети — для отката раньше
		/// оставшихся встроенных приёмов. Сначала по всему списку кандидатов сети: встроенный или
		/// непроверенный кандидат, стоящий первым, не должен прятать подтверждённую свою. Если
		/// кандидата-своей в сети нет (фоновая проба подтверждённые формы не проверяет, а в новой
		/// сети запись ещё не сделана) — по подтверждённым своим для хоста и его семьи
		/// (AutoTuneCustomIds): иначе Failover шёл бы по цепочке встроенных приёмов, хотя своя
		/// для этого хоста уже подтверждена.</summary>
		private static int PreferredOwnCandidate(string sni, int cur, int[] tried)
		{
			try
			{
				int[] array = ShadowLearn.CandidatesFor(sni, LocalNet);
				foreach (int num in array)
				{
					if (num < 100 || num == cur || (tried != null && Array.IndexOf(tried, num) >= 0))
					{
						continue;
					}
					if (CustomStrategies.IsVerifiedUsable(num))
					{
						return num;
					}
				}
				int[] own = CustomStrategies.AutoTuneCustomIds(sni);
				foreach (int num2 in own)
				{
					if (num2 == cur || (tried != null && Array.IndexOf(tried, num2) >= 0))
					{
						continue;
					}
					if (CustomStrategies.IsVerifiedUsable(num2))
					{
						return num2;
					}
				}
			}
			catch
			{
			}
			return -1;
		}

		public static void SetHostTrick(string host, int trick)
		{
			SetHostTrick(host, trick, null);
		}

		internal static bool SetHostTrick(string host, int trick, string expectedNet)
		{
			if (string.IsNullOrEmpty(host))
			{
				return false;
			}
			if (LocalNet.Length == 0)
			{
				LogFirst("trick:none", " сеть не определена — приём не запоминаю (чтобы не перенести его в другую сеть)");
				return false;
			}
			if (trick < 0 || trick == 7 || (trick > TrickMaxBuilt && (trick < 100 || !CustomStrategies.Exists(trick))))
			{
				return false;
			}
			if (IsVoiceMediaHost(host))
			{
				return false;
			}
			lock (Sync)
			{
				string localNet = LocalNet;
				if (expectedNet != null && !string.Equals(localNet, expectedNet, StringComparison.Ordinal))
				{
					return false;
				}
				if (localNet.Length == 0)
				{
					return false;
				}
				TrickByHost[host] = trick;
				string text = NetHostKey(localNet, host);
				TrickByNetHost[text] = trick;
				TrickStamp["nh|" + text] = DateTime.Now;
				NetHostKnown.Add(host);
				TrickStamp["host|" + host] = DateTime.Now;
				FailChain.Remove(host);
			}
			if (!SaveTricks())
			{
				MarkTricksDirty();
			}
			return true;
		}

		public static int GetHostTrick(string host)
		{
			if (!string.IsNullOrEmpty(host))
			{
				return TrickOrDefault(host);
			}
			return 0;
		}

		public static bool IsOffActive(string host)
		{
			if (string.IsNullOrEmpty(host))
			{
				return false;
			}
			lock (Sync)
			{
				string text = NetHostKey(LocalNet, host);
				int value;
				if (LocalNet.Length > 0 && TrickByNetHost.TryGetValue(text, out value))
				{
					return value == 2 && !OffExpiredLocked("nh|" + text, value);
				}
				if (LocalNet.Length == 0)
				{
					return false;
				}
				if (NetHostKnown.Contains(host))
				{
					return false;
				}
				if (!TrickByHost.TryGetValue(host, out value))
				{
					return false;
				}
				return value == 2 && !OffExpiredLocked("host|" + host, value);
			}
		}

		private static void RebuildKnownLocked()
		{
			NetHostKnown.Clear();
			foreach (string key in TrickByNetHost.Keys)
			{
				string text = HostOfKey(key);
				if (text.Length > 0)
				{
					NetHostKnown.Add(text);
				}
			}
		}

		public static string[] FlaggedHosts()
		{
			List<string> list = new List<string>();
			lock (Sync)
			{
				foreach (KeyValuePair<string, int> item in StallCount)
				{
					list.Add(item.Key);
				}
			}
			return list.ToArray();
		}

		private static int TrickOrDefault(string host)
		{
			return TrickOrDefault(host, LocalNet);
		}

		private static int TrickOrDefault(string host, string net)
		{
			lock (Sync)
			{
				if (net == null)
				{
					net = "";
				}
				string text = NetHostKey(net, host);
				int value;
				if (net.Length > 0 && TrickByNetHost.TryGetValue(text, out value))
				{
					if (!OffExpiredLocked("nh|" + text, value))
					{
						return NormalizeTrick(value);
					}
					FakeFailAt.Remove(host);
				}
				if (NetHostKnown.Contains(host))
				{
					return DefaultTrickFor(host);
				}
				if (TrickByHost.TryGetValue(host, out value))
				{
					if (!OffExpiredLocked("host|" + host, value))
					{
						return NormalizeTrick(value);
					}
					FakeFailAt.Remove(host);
				}
			}
			return DefaultTrickFor(host);
		}
    }
}

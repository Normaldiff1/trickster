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
				return StrategyState.TricksPath;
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

		internal static string TrickName(int t)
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
			lock (StrategyState.Gate)
			{
				foreach (KeyValuePair<string, int> item in StrategyState.TrickByHost)
				{
					if (includeZero || item.Value != 0)
					{
						list.Add("приём: " + item.Key + " → " + TrickName(item.Value));
					}
				}
				foreach (KeyValuePair<string, int> item2 in StrategyState.TrickByNet)
				{
					if (includeZero || item2.Value != 0)
					{
						list.Add("подсеть: " + item2.Key + " → " + TrickName(item2.Value));
					}
				}
				foreach (KeyValuePair<string, int> item3 in StrategyState.TrickByNetHost)
				{
					list.Add("сеть+хост: " + item3.Key.Replace("|", " → ") + " = " + TrickName(item3.Value));
				}
			}
			return list.ToArray();
		}

		internal static bool IsDiscordFamily(string host)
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
			StrategyState.Load();
			StrategyState.MigrateLegacy();
		}


		private static void LoadTricks()
		{
			StrategyState.Load();
			StrategyState.MigrateLegacy();
		}

		/// <summary>Забыть выученные приёмы (по хостам, подсетям и сеть+хост), чтобы движок
		/// подобрал их заново. Возвращает число удалённых записей.</summary>
		internal static int ResetLearnedTricks()
		{
			int count = StrategyState.ResetLearnedTricks();
			Log("Трикстер: выученные приёмы сброшены (" + count + " записей)");
			return count;
		}

		private static void MarkTricksDirty()
		{
			StrategyState.MarkDirty();
		}

		public static void FlushTricksIfDirty()
		{
			StrategyState.FlushIfDirty();
		}

		private static bool SaveTricks()
		{
			return StrategyState.Save();
		}

		public static void ForgetHostTrick(string host)
		{
			StrategyState.ForgetHostTrick(host);
		}

		private static string EncField(string s)
		{
			return StrategyState.EncField(s);
		}

		private static string DecField(string s)
		{
			return StrategyState.DecField(s);
		}

		private static string NetHostKey(string net, string host)
		{
			return StrategyState.NetHostKey(net, host);
		}

		private static string NetOfKey(string key)
		{
			return StrategyState.NetOfKey(key);
		}

		private static string HostOfKey(string key)
		{
			return StrategyState.HostOfKey(key);
		}

		private static string StampOf(string key)
		{
			return StrategyState.StampOf(key);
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
			lock (StrategyState.Gate)
			{
				string text2 = StrategyState.NetHostKey(LocalNet, sni ?? "");
				int value;
				if (sni != null && StrategyState.TrickByNetHost.TryGetValue(text2, out value))
				{
					if (!StrategyState.OffExpiredLocked("nh|" + text2, value))
					{
						return NormalizeTrick(value);
					}
					flag = true;
				}
				if (sni != null && StrategyState.NetHostKnown.Contains(sni))
				{
					StrategyState.FakeFailAt.Remove(sni);
					return NormalizeTrick(DefaultTrickFor(sni));
				}
				if (sni != null && StrategyState.TrickByHost.TryGetValue(sni, out value))
				{
					if (!StrategyState.OffExpiredLocked("host|" + sni, value))
					{
						return NormalizeTrick(value);
					}
					flag = true;
				}
				if (!IsDiscordFamily(sni) && StrategyState.TrickByNet.TryGetValue(text, out value) && !StrategyState.OffExpiredLocked("net|" + text, value))
				{
					return NormalizeTrick(value);
				}
				if (flag)
				{
					StrategyState.FakeFailAt.Remove(sni);
				}
			}
			return NormalizeTrick(DefaultTrickFor(sni));
		}

		private static bool OffExpiredLocked(string stampKey, int t)
		{
			return StrategyState.OffExpiredLocked(stampKey, t);
		}

		public static void DropExpiredOff()
		{
			StrategyState.DropExpiredOff();
		}

		public static int ClearOffRecords()
		{
			return StrategyState.ClearOffRecords();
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
			Failover(sni, -1);
		}

		/// <summary>Сменить приём для хоста после отказа. expectedTrick &gt;= 0 — событие относится к этому
		/// приёму: если хост уже переключился (RST, релей, другая проба, stall), возвращаем false и ничего
		/// не меняем. Проверка ожидаемого приёма, изменение состояния и запись отказа идут под одним Gate
		/// (MINOR Kimi 29.12.2026): событие от прежнего приёма не может сдвинуть уже новый приём.
		/// Возвращает true, если событие обработано (приём был тот же, что ожидали).</summary>
		private static bool Failover(string sni, int expectedTrick)
		{
			if (IsVoiceMediaHost(sni))
			{
				return false;
			}
			bool clearCh = false;
			lock (StrategyState.Gate)
			{
				string localNet = LocalNet;
				if (expectedTrick >= 0 && (localNet.Length == 0 || TrickOrDefault(sni, localNet) != expectedTrick))
				{
					return false;
				}
				if (localNet.Length == 0)
				{
					return false;
				}
				int num = TrickOrDefault(sni, localNet);
				if (expectedTrick >= 0 && num != expectedTrick)
				{
					return false;
				}
				if (num == 2)
				{
					return false;
				}
				// волну считаем только по выученным приёмам: отказ дефолтного hostfakesplit (на новом хосте или сразу
				// после сброса выученного) говорит о сети/сервере, а не о том, что перестал работать выбранный приём
				if (IsEstablishedTrick(sni, localNet, num))
				{
					NoteHostFail(sni);
				}
				bool flag = false;
				bool failedAtFakeBefore = false;
				lock (StrategyState.Gate)
				{
					if (num == 1)
				{
					if (StrategyState.FailHosts.Count > 255)
					{
						StrategyState.FailHosts.Clear();
						StrategyState.FakeFailAt.Clear();
					}
					flag = StrategyState.FailHosts.Add(sni);
					DateTime now = DateTime.Now;
					DateTime value;
					failedAtFakeBefore = IsSecondFakeFail(StrategyState.FakeFailAt.TryGetValue(sni, out value) ? new DateTime?(value) : ((DateTime?)null), now, 10);
					StrategyState.FakeFailAt[sni] = now;
					if (StrategyState.FakeFailAt.Count > 256)
					{
						StrategyState.FakeFailAt.Clear();
					}
				}
			}
			bool hasMultiPattern = _multiPattern != null && _multiPattern.Length > 0;
			int[] tried;
			lock (StrategyState.Gate)
			{
				if (StrategyState.FailChain.Count > 512)
				{
					StrategyState.FailChain.Clear();
				}
				StrategyState.FailChainState chain;
				if (!StrategyState.FailChain.TryGetValue(sni, out chain) || !string.Equals(chain.Net, localNet, StringComparison.Ordinal))
				{
					chain = new StrategyState.FailChainState();
					chain.Net = localNet;
					StrategyState.FailChain[sni] = chain;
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
				lock (StrategyState.Gate)
				{
					StrategyState.FailChain.Remove(sni);
				}
				if (flag)
				{
					LastFailure = sni;
					Interlocked.Increment(ref _failures);
				}
				if (CommitLearnLocked(sni, 2, localNet))
				{
					clearCh = true;
					if (Log != null)
					{
						Log("Трикстер: " + sni + " — fake не помог дважды, хост без обхода (" + 30 + " мин, потом проверю снова)");
					}
				}
			}
			else
			{
				bool tryCommit = true;
				if (num2 == num)
				{
					if (IsCountedFailure(num, num2) && flag)
					{
						LastFailure = sni;
						Interlocked.Increment(ref _failures);
					}
					if (num3 < 0)
					{
						tryCommit = false;
					}
					else
					{
						num2 = num3;
					}
				}
				if (tryCommit)
				{
					string text = TrickName(num);
					if (CommitLearnLocked(sni, num2, localNet))
					{
						clearCh = true;
						lock (StrategyState.Gate)
						{
							StrategyState.FailChainState done;
							if (StrategyState.FailChain.TryGetValue(sni, out done))
							{
								done.Tried.Add(num2);
							}
						}
						if (Log != null)
						{
							string metRating = StrategyMetrics.Describe(sni, num2);
							Log("Трикстер: " + sni + " не пробилось " + text + " → переключаюсь на " + TrickName(num2) + " (запомнил за хостом)" + (metRating.Length > 0 ? ", рейтинг: " + metRating : ""));
						}
					}
				}
			}
			}
			if (clearCh)
			{
				lock (Sync)
				{
					ChSeen.Clear();
					ChSeenAt.Clear();
				}
			}
			return true;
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
			bool ok;
			lock (StrategyState.Gate)
			{
				ok = CommitLearnLocked(sni, trick, expectedNet);
			}
			if (ok)
			{
				lock (Sync)
				{
					ChSeen.Clear();
					ChSeenAt.Clear();
				}
			}
			return ok;
		}

		// вызывается под Gate; Sync (очистку ChSeen) берёт вызывающий после освобождения Gate:
		// в RespLoop/RST порядок захвата Sync → Gate, поэтому Gate → Sync внутри Failover недопустим
		private static bool CommitLearnLocked(string sni, int trick, string expectedNet)
		{
			if (!string.Equals(LocalNet, expectedNet, StringComparison.Ordinal))
			{
				return false;
			}
			StrategyState.TrickByHost[sni] = trick;
			StrategyState.NetHostKnown.Add(sni);
			string text = StrategyState.NetHostKey(expectedNet, sni);
			StrategyState.TrickByNetHost[text] = trick;
			StrategyState.TrickStamp["nh|" + text] = DateTime.Now;
			StrategyState.TrickStamp["host|" + sni] = DateTime.Now;
			StrategyState.MarkDirty();   // 2.31.1: под тем же Gate, что и изменение (иначе FlushAndLoad между ними потеряет запись)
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
			lock (StrategyState.Gate)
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
				StrategyState.TrickByHost[host] = trick;
				string text = StrategyState.NetHostKey(localNet, host);
				StrategyState.TrickByNetHost[text] = trick;
				StrategyState.TrickStamp["nh|" + text] = DateTime.Now;
				StrategyState.NetHostKnown.Add(host);
				StrategyState.TrickStamp["host|" + host] = DateTime.Now;
				StrategyState.FailChain.Remove(host);
				if (!StrategyState.Save())   // 2.31.1: запись под тем же Gate, что и изменение
				{
					StrategyState.MarkDirty();
				}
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
			lock (StrategyState.Gate)
			{
				string text = StrategyState.NetHostKey(LocalNet, host);
				int value;
				if (LocalNet.Length > 0 && StrategyState.TrickByNetHost.TryGetValue(text, out value))
				{
					return value == 2 && !StrategyState.OffExpiredLocked("nh|" + text, value);
				}
				if (LocalNet.Length == 0)
				{
					return false;
				}
				if (StrategyState.NetHostKnown.Contains(host))
				{
					return false;
				}
				if (!StrategyState.TrickByHost.TryGetValue(host, out value))
				{
					return false;
				}
				return value == 2 && !StrategyState.OffExpiredLocked("host|" + host, value);
			}
		}

		private static void RebuildKnownLocked()
		{
			StrategyState.RebuildKnownLocked();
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

		// приём выучен за хостом (или своя стратегия): только отказ такого приёма двигает волну блокировок
		private static bool IsEstablishedTrick(string host, string net, int trick)
		{
			if (trick >= 100)
			{
				return true;
			}
			int t = NormalizeTrick(trick);
			int value;
			if (net != null && net.Length > 0)
			{
				string text = StrategyState.NetHostKey(net, host);
				if (StrategyState.TrickByNetHost.TryGetValue(text, out value) && NormalizeTrick(value) == t && !StrategyState.OffExpiredLocked("nh|" + text, value))
				{
					return true;
				}
			}
			// хост уже имеет записи других сетей: в этой сети действует дефолт, а не старый TrickByHost
			// (MINOR DeepSeek 29.12.2026: иначе дефолтный отказ после смены сети поднимал ложную волну)
			if (StrategyState.NetHostKnown.Contains(host))
			{
				return false;
			}
			if (StrategyState.TrickByHost.TryGetValue(host, out value) && NormalizeTrick(value) == t && !StrategyState.OffExpiredLocked("host|" + host, value))
			{
				return true;
			}
			return false;
		}

		private static int TrickOrDefault(string host, string net)
		{
			lock (StrategyState.Gate)
			{
				if (net == null)
				{
					net = "";
				}
				string text = StrategyState.NetHostKey(net, host);
				int value;
				if (net.Length > 0 && StrategyState.TrickByNetHost.TryGetValue(text, out value))
				{
					if (!StrategyState.OffExpiredLocked("nh|" + text, value))
					{
						return NormalizeTrick(value);
					}
					StrategyState.FakeFailAt.Remove(host);
				}
				if (StrategyState.NetHostKnown.Contains(host))
				{
					return DefaultTrickFor(host);
				}
				if (StrategyState.TrickByHost.TryGetValue(host, out value))
				{
					if (!StrategyState.OffExpiredLocked("host|" + host, value))
					{
						return NormalizeTrick(value);
					}
					StrategyState.FakeFailAt.Remove(host);
				}
			}
			return DefaultTrickFor(host);
		}
    }
}

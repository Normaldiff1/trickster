using System;
using System.Collections.Generic;

namespace Trickster
{
	/// <summary>Детектор волн: если за минуту провалились три разных хоста,
	/// это не единичный сбой, а смена правил у DPI — тогда меняем семейство приёма.</summary>
	internal static partial class TricksterEngine
	{
		private static readonly object WaveLock = new object();
		private static readonly Dictionary<string, DateTime> WaveFails = new Dictionary<string, DateTime>();
		private static DateTime _waveUntil = DateTime.MinValue;
		private static int _waveFamily = -1;
		private static int _waveCount;

		/// <summary>Волна активна (следующие 120 секунд после срабатывания).</summary>
		internal static bool InWave
		{
			get
			{
				lock (WaveLock)
				{
					return DateTime.Now < _waveUntil;
				}
			}
		}

		internal static int WaveCount
		{
			get
			{
				lock (WaveLock)
				{
					return _waveCount;
				}
			}
		}

		internal static string WaveFamily
		{
			get
			{
				lock (WaveLock)
				{
					return WaveFamilyName(_waveFamily);
				}
			}
		}

		/// <summary>Провал хоста: три разных хоста за минуту = волна блокировок.</summary>
		internal static void NoteHostFail(string host)
		{
			if (string.IsNullOrEmpty(host))
			{
				return;
			}
			bool flag = false;
			int num = 0;
			lock (WaveLock)
			{
				// массовый затык (сеть моргнула) — не копим отказы в волну; проверка под тем же замком,
				// что и ClearWaveFails в StallBurstBatch (MINOR DeepSeek 29.12.2026)
				if (StallBurstActive(DateTime.UtcNow.Ticks))
				{
					return;
				}
				DateTime now = DateTime.Now;
				WaveFails[host] = now;
				List<string> list = null;
				foreach (KeyValuePair<string, DateTime> item in WaveFails)
				{
					if ((now - item.Value).TotalSeconds > 60.0)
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
						WaveFails.Remove(item2);
					}
				}
				num = WaveFails.Count;
				if (num >= 3 && now >= _waveUntil)
				{
					_waveUntil = now.AddSeconds(120.0);
					_waveFamily = NextWaveFamily(_waveFamily);
					_waveCount++;
					flag = true;
				}
			}
			if (flag)
			{
				if (Log != null)
				{
					Log("Трикстер: волна блокировок (" + num + " хоста за минуту) — сбрасываю выученные приёмы, семейство " + WaveFamily);
				}
				if (!IsSelfTestRun())
				{
					ResetLearnedTricks();
				}
			}
		}

		internal static void ResetWaveForTest()
		{
			lock (WaveLock)
			{
				WaveFails.Clear();
				_waveUntil = DateTime.MinValue;
				_waveFamily = -1;
				_waveCount = 0;
			}
			StallBurstReset();
		}

		// массовый затык: уже накопленные отказы за минуту больше не считаем волной
		internal static void ClearWaveFails()
		{
			lock (WaveLock)
			{
				WaveFails.Clear();
			}
		}

		private static bool IsSelfTestRun()
		{
			string[] commandLineArgs = Environment.GetCommandLineArgs();
			for (int i = 0; i < commandLineArgs.Length; i++)
			{
				if (commandLineArgs[i] == "--selftest")
				{
					return true;
				}
			}
			return false;
		}
		/// <summary>Приём из следующего семейства — сменить сигнатуру, а не позицию.</summary>
		internal static int WaveTrick(int trick)
		{
			if (!InWave)
			{
				return trick;
			}
			int num;
			lock (WaveLock)
			{
				num = _waveFamily;
			}
			if (num < 0)
			{
				return trick;
			}
			int num2 = WaveFamilyTrick(num);
			if (num2 == trick)
			{
				return trick;
			}
			if (num2 == 3 && (_multiPattern == null || _multiPattern.Length == 0))
			{
				return trick;
			}
			if (num2 == 4 && (_googlePattern == null || _googlePattern.Length == 0))
			{
				return trick;
			}
			return num2;
		}

		private static int WaveFamilyOf(int trick)
		{
			switch (trick)
			{
			case 0: return 0;
			case 1: return 1;
			case 3: return 2;
			case 4: return 3;
			case 5: return 4;
			case 6: return 5;
			default: return 1;
			}
		}

		private static int WaveFamilyTrick(int family)
		{
			switch (family)
			{
			case 0: return 0;
			case 1: return 1;
			case 2: return 3;
			case 3: return 4;
			case 4: return 5;
			case 5: return 6;
			default: return 1;
			}
		}

		private static int NextWaveFamily(int family)
		{
			int num = ((family < 0) ? 0 : (family + 1));
			if (num > 5)
			{
				num = 0;
			}
			return num;
		}

		private static string WaveFamilyName(int family)
		{
			switch (family)
			{
			case 0: return "hostfakesplit";
			case 1: return "fake";
			case 2: return "fake+multisplit+seqovl";
			case 3: return "multisplit";
			case 4: return "multisplit+seqovl";
			case 5: return "fakedsplit";
			default: return "fake";
			}
		}
	}
}

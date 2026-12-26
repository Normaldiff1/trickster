using System;
using System.Threading;
using Microsoft.Win32;

namespace Trickster
{
	/// <summary>Разброс параметров подделки: одно и то же соединение не должно
	/// выглядеть одинаково при каждом рукопожатии — иначе DPI зацепится за сигнатуру.</summary>
	internal static partial class TricksterEngine
	{
		private static volatile bool _jitterLoaded;
		private static volatile bool _jitterOn = true;
		private static readonly Random JitterRnd = new Random();
		private static readonly object JitterLock = new object();

		/// <summary>Разброс включён (ключ HKCU\Software\Trickster\Jitter, по умолчанию 1).</summary>
		internal static bool JitterOn
		{
			get
			{
				LoadJitter();
				return _jitterOn;
			}
		}

		internal static void SetJitterForTest(bool on)
		{
			_jitterOn = on;
			_jitterLoaded = true;
		}

		/// <summary>Перечитать Jitter из реестра (после применения пресета настроек).</summary>
		internal static void ReloadJitter()
		{
			lock (JitterLock)
			{
				_jitterLoaded = false;
				LoadJitter();
			}
		}

		private static void LoadJitter()
		{
			if (_jitterLoaded)
			{
				return;
			}
			lock (JitterLock)
			{
				if (_jitterLoaded)
				{
					return;
				}
				bool on = _jitterOn;
				try
				{
					using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Trickster"))
					{
						if (registryKey != null)
						{
							object value = registryKey.GetValue("Jitter");
							if (value != null)
							{
								on = Convert.ToInt32(value) == 1;
							}
						}
					}
				}
				catch
				{
				}
				_jitterOn = on;
				_jitterLoaded = true;
			}
		}

		private static int NextJitter(int span)
		{
			lock (JitterLock)
			{
				return JitterRnd.Next(span + 1);
			}
		}

		/// <summary>TTL подделки: ±1 вокруг выбранного, в коридоре 2..64.</summary>
		internal static int JitterTtl(int ttl)
		{
			if (!JitterOn || ttl <= 0)
			{
				return ttl;
			}
			int num = ttl + NextJitter(2) - 1;
			if (num < 2)
			{
				num = 2;
			}
			if (num > 64)
			{
				num = 64;
			}
			return num;
		}

		/// <summary>Позиция сплита: сдвиг 0..+2, чтобы границы фрагментов не совпадали.</summary>
		internal static int JitterSplit(int pos, int payload)
		{
			if (!JitterOn || pos <= 0)
			{
				return pos;
			}
			int max = payload - 8;
			if (max < 2)
			{
				return pos;
			}
			int num = pos + NextJitter(2);
			if (num < 1)
			{
				num = 1;
			}
			if (num > max)
			{
				num = max;
			}
			return num;
		}

	}
}

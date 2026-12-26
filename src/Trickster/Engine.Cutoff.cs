using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32;

namespace Trickster
{
	/// <summary>
	/// Ограничение обхода по потоку: start/cutoff как --dpi-desync-start/--dpi-desync-cutoff в zapret.
	/// DPI обычно читает только первые пакеты потока, поэтому бесконечно подделывать смысла нет:
	/// это шум в журнале и лишние подделки. По умолчанию выключено (0/0) — поведение не меняется.
	/// </summary>
	internal static partial class TricksterEngine
	{
		private static readonly object CutSync = new object();
		private static Dictionary<string, int> _flowDesync = new Dictionary<string, int>(256);
		private static volatile bool _cutLoaded;
		private static int _desyncStart;
		private static int _desyncCutoff;

		/// <summary>С какого по счёту пакета потока начинать обход (0 — с первого).</summary>
		internal static int DesyncStart
		{
			get { LoadCutSettings(); return _desyncStart; }
		}

		/// <summary>После скольких обойдённых пакетов потока перестать обходить (0 — без ограничения).</summary>
		internal static int DesyncCutoff
		{
			get { LoadCutSettings(); return _desyncCutoff; }
		}

		private static void LoadCutSettings()
		{
			if (_cutLoaded)
			{
				return;
			}
			lock (CutSync)
			{
				if (_cutLoaded)
				{
					return;
				}
				_desyncStart = 0;
				_desyncCutoff = 0;
				try
				{
					using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Trickster"))
					{
						if (k != null)
						{
							object s = k.GetValue("DesyncStart");
							if (s != null)
							{
								int n = Convert.ToInt32(s);
								if (n >= 0 && n <= 16)
								{
									_desyncStart = n;
								}
							}
							object c = k.GetValue("DesyncCutoff");
							if (c != null)
							{
								int n = Convert.ToInt32(c);
								if (n >= 0 && n <= 64)
								{
									_desyncCutoff = n;
								}
							}
						}
					}
				}
				catch
				{
				}
				_cutLoaded = true;   // флаг публикуем только после чтения значений
			}
		}

		/// <summary>Перечитать ключи после смены настройки.</summary>
		internal static void ReloadCutSettings()
		{
			lock (CutSync)
			{
				_cutLoaded = false;
				LoadCutSettings();
			}
		}

		private static string FlowKeyOf(byte[] packet, int ipHdr, int tcpHdr)
		{
			// ключ: адрес и порт источника + адрес и порт назначения
			return ((uint)((packet[12] << 24) | (packet[13] << 16) | (packet[14] << 8) | packet[15])).ToString("x8") + ":" +
				((packet[ipHdr] << 8) | packet[ipHdr + 1]).ToString("x4") + ">" +
				((uint)((packet[16] << 24) | (packet[17] << 16) | (packet[18] << 8) | packet[19])).ToString("x8") + ":" +
				((packet[ipHdr + 2] << 8) | packet[ipHdr + 3]).ToString("x4");
		}

		/// <summary>
		/// Можно ли обходить этот пакет с учётом start/cutoff потока.
		/// Счётчик ведётся по 5-tuple, поэтому «второй поток» не съедает бюджет первого.
		/// </summary>
		internal static bool CutoffAllows(byte[] packet, int ipHdr, int tcpHdr)
		{
			LoadCutSettings();
			if (_desyncStart <= 0 && _desyncCutoff <= 0)
			{
				return true;
			}
			if (packet == null || ipHdr < 20 || tcpHdr < ipHdr || tcpHdr + 20 > packet.Length)
			{
				return true;
			}
			string key = FlowKeyOf(packet, ipHdr, tcpHdr);
			lock (CutSync)
			{
				if (_flowDesync.Count > 4096)
				{
					// ponytail: сброс всего словаря вместо LRU — потоки живут секунды, этого хватает
					_flowDesync.Clear();
				}
				int n;
				if (!_flowDesync.TryGetValue(key, out n))
				{
					n = 0;
				}
				n++;
				_flowDesync[key] = n;
				if (n <= _desyncStart)
				{
					return false;
				}
				if (_desyncCutoff > 0 && n > _desyncStart + _desyncCutoff)
				{
					return false;
				}
			}
			return true;
		}

		/// <summary>Подмена настроек для offline-проверок.</summary>
		internal static void SetCutoffForTest(int start, int cutoff)
		{
			lock (CutSync)
			{
				_desyncStart = start;
				_desyncCutoff = cutoff;
				_cutLoaded = true;
				_flowDesync.Clear();
			}
		}

		internal static void ResetCutoffForTest()
		{
			lock (CutSync)
			{
				_flowDesync.Clear();
			}
		}
	}
}

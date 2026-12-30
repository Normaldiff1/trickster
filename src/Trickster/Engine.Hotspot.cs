using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;

namespace Trickster
{
	/// <summary>Параметры Wi-Fi точки доступа Windows (Мобильный хот-спот / Wi-Fi Direct) через WinRT.
	/// В сборке .NET Framework 4.8 нет ссылок на WinRT-метаданные, поэтому вызовы идут через
	/// powershell.exe (как автоподъём точки в Engine.Relay.cs): ввод — переменными окружения,
	/// вывод — строками key=value в UTF-8.</summary>
	internal static partial class TricksterEngine
	{
		private const string HotspotQueryScript = "$ErrorActionPreference='Stop'; try { $p=[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]::GetInternetConnectionProfile(); if($null -eq $p){ 'error=Windows не видит подключение к интернету'; exit 0 }; $m=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]::CreateFromConnectionProfile($p); if($null -eq $m){ 'error=Windows не дала доступ к точке доступа'; exit 0 }; $c=$m.GetCurrentAccessPointConfiguration(); 'state=' + [string]$m.TetheringOperationalState; 'clients=' + $m.ClientCount; 'ssid=' + $c.Ssid; 'pass=' + $c.Passphrase; 'band=' + [int]$c.Band } catch { 'error=' + $_.Exception.Message }";

		private const string HotspotApplyScript = "$ErrorActionPreference='Stop'; try { $p=[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]::GetInternetConnectionProfile(); if($null -eq $p){ 'error=Windows не видит подключение к интернету'; exit 0 }; $m=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]::CreateFromConnectionProfile($p); if($null -eq $m){ 'error=Windows не дала доступ к точке доступа'; exit 0 }; $cfg=[Activator]::CreateInstance([Windows.Networking.NetworkOperators.NetworkOperatorTetheringAccessPointConfiguration,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]); $cfg.Ssid=$env:TRICKSTER_SSID; $cfg.Passphrase=$env:TRICKSTER_PASS; $bt=[Windows.Networking.NetworkOperators.TetheringWiFiBand,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]; if($env:TRICKSTER_BAND -eq '1'){ $cfg.Band=[Enum]::Parse($bt,'TwoPointFourGigahertz') } elseif($env:TRICKSTER_BAND -eq '2'){ $cfg.Band=[Enum]::Parse($bt,'FiveGigahertz') } else { $cfg.Band=[Enum]::Parse($bt,'Auto') }; $null=$m.ConfigureAccessPointAsync($cfg); for($i=0;$i -lt 25;$i++){ Start-Sleep -Milliseconds 300; $c=$m.GetCurrentAccessPointConfiguration(); if($c.Ssid -eq $env:TRICKSTER_SSID -and $c.Passphrase -eq $env:TRICKSTER_PASS -and [int]$c.Band -eq [int]$cfg.Band){ break } }; $c=$m.GetCurrentAccessPointConfiguration(); if($c.Ssid -ne $env:TRICKSTER_SSID){ 'error=Windows не приняла имя точки (до 32 байт, без управляющих символов)'; exit 0 }; if($c.Passphrase -ne $env:TRICKSTER_PASS){ 'error=Windows не приняла пароль (нужно от 8 до 63 символов)'; exit 0 }; if([int]$c.Band -ne [int]$cfg.Band){ 'error=этот адаптер не поддерживает выбранный диапазон'; exit 0 }; 'ok=1'; 'state=' + [string]$m.TetheringOperationalState } catch { 'error=' + $_.Exception.Message }";

		private const string HotspotPowerScript = "$ErrorActionPreference='Stop'; try { $p=[Windows.Networking.Connectivity.NetworkInformation,Windows.Networking.Connectivity,ContentType=WindowsRuntime]::GetInternetConnectionProfile(); if($null -eq $p){ 'error=Windows не видит подключение к интернету'; exit 0 }; $m=[Windows.Networking.NetworkOperators.NetworkOperatorTetheringManager,Windows.Networking.NetworkOperators,ContentType=WindowsRuntime]::CreateFromConnectionProfile($p); if($null -eq $m){ 'error=Windows не дала доступ к точке доступа'; exit 0 }; if($env:TRICKSTER_POWER -eq '1'){ if([int]$m.TetheringOperationalState -ne 1){ $null=$m.StartTetheringAsync() }; for($i=0;$i -lt 30;$i++){ Start-Sleep -Milliseconds 300; if([int]$m.TetheringOperationalState -eq 1){ 'ok=1'; exit 0 } }; 'error=точка доступа не включилась за 9 секунд' } else { if([int]$m.TetheringOperationalState -ne 2){ $null=$m.StopTetheringAsync() }; for($i=0;$i -lt 30;$i++){ Start-Sleep -Milliseconds 300; if([int]$m.TetheringOperationalState -eq 2){ 'ok=1'; exit 0 } }; 'error=точка доступа не выключилась за 9 секунд' } } catch { 'error=' + $_.Exception.Message }";

		// Идёт переключение точки доступа из интерфейса: сторож релея в это время не снимает запрет
		// «выключено тумблером» по ещё не пропавшему адресу 192.168.137.1.
		private static int _hotspotPowerSwitching;
		internal static bool HotspotPowerSwitching { get { return Volatile.Read(ref _hotspotPowerSwitching) > 0; } }
		internal static void BeginHotspotPowerSwitch() { Interlocked.Increment(ref _hotspotPowerSwitching); }
		internal static void EndHotspotPowerSwitch() { Interlocked.Decrement(ref _hotspotPowerSwitching); }

		/// <summary>Проверка имени и пароля до запуска PowerShell: ошибки ввода видны сразу.</summary>
		public static bool HotspotWifiValid(string ssid, string pass, out string error)
		{
			error = null;
			string name = ssid ?? "";
			if (name.Trim().Length == 0)
			{
				error = "Укажи имя точки доступа (SSID).";
				return false;
			}
			if (Encoding.UTF8.GetByteCount(name) > 32)
			{
				error = "Имя точки длиннее 32 байт — сократи.";
				return false;
			}
			foreach (char ch in name)
			{
				if (ch < ' ' || ch == (char)127)
				{
					error = "В имени точки есть управляющие символы.";
					return false;
				}
			}
			string pwd = pass ?? "";
			if (pwd.Length < 8 || pwd.Length > 63)
			{
				error = "Пароль точки доступа — от 8 до 63 символов.";
				return false;
			}
			foreach (char ch in pwd)
			{
				if (ch < ' ' || ch == (char)127)
				{
					error = "В пароле есть управляющие символы.";
					return false;
				}
			}
			return true;
		}

		/// <summary>Текущие параметры точки доступа из Windows. state: 0 нет данных, 1 On, 2 Off, 3 InTransition; band: 0 Auto, 1 2.4 ГГц, 2 5 ГГц.</summary>
		public static bool HotspotWifiQuery(out string ssid, out string pass, out int band, out int state, out int clients, out string error)
		{
			ssid = ""; pass = ""; band = 0; state = 0; clients = 0; error = null;
			string failure;
			string raw = RunHotspotPs(HotspotQueryScript, null, null, 8000, out failure);
			if (raw == null)
			{
				error = failure ?? "Windows не ответила за 8 секунд";
				return false;
			}
			Dictionary<string, string> map = ParseHotspotOutput(raw);
			if (map.ContainsKey("error"))
			{
				error = map["error"];
				return false;
			}
			string st = map.ContainsKey("state") ? map["state"] : "";
			state = HotspotParseState(st);
			if (state == 0)
			{
				// пустой или нечитаемый вывод — не успех: иначе UI сотрёт поля и покажет «нет данных» как норму
				error = "Windows не сообщила состояние точки доступа";
				return false;
			}
			int.TryParse(map.ContainsKey("band") ? map["band"] : "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out band);
			if (band < 0 || band > 2) band = 0;
			int.TryParse(map.ContainsKey("clients") ? map["clients"] : "0", NumberStyles.Integer, CultureInfo.InvariantCulture, out clients);
			if (clients < 0) clients = 0;
			ssid = map.ContainsKey("ssid") ? map["ssid"] : "";
			pass = map.ContainsKey("pass") ? map["pass"] : "";
			return true;
		}

		/// <summary>TetheringOperationalState → 1 On, 2 Off, 3 InTransition; 0 — не распознано.</summary>
		internal static int HotspotParseState(string st)
		{
			if (string.Equals(st, "On", StringComparison.OrdinalIgnoreCase)) return 1;
			if (string.Equals(st, "Off", StringComparison.OrdinalIgnoreCase)) return 2;
			if (string.Equals(st, "InTransition", StringComparison.OrdinalIgnoreCase)) return 3;
			return 0;
		}

		/// <summary>Применить имя, пароль и диапазон. Точка доступа при этом перезапускается — телефон нужно переподключить.</summary>
		public static bool HotspotWifiApply(string ssid, string pass, int band, out string error)
		{
			error = null;
			if (!HotspotWifiValid(ssid, pass, out error)) return false;
			string bandArg = (band == 1 || band == 2) ? band.ToString(CultureInfo.InvariantCulture) : "0";
			string failure;
			string raw = RunHotspotPs(HotspotApplyScript,
				new string[] { "TRICKSTER_SSID", "TRICKSTER_PASS", "TRICKSTER_BAND" },
				new string[] { ssid ?? "", pass ?? "", bandArg }, 14000, out failure);
			if (raw == null)
			{
				error = failure ?? "Windows не ответила за 14 секунд";
				return false;
			}
			Dictionary<string, string> map = ParseHotspotOutput(raw);
			if (map.ContainsKey("error"))
			{
				error = map["error"];
				return false;
			}
			if (!map.ContainsKey("ok"))
			{
				error = "Windows не подтвердила новые параметры";
				return false;
			}
			return true;
		}

		/// <summary>Включить или выключить точку доступа Windows.</summary>
		public static bool HotspotWifiPower(bool on, out string error)
		{
			error = null;
			BeginHotspotPowerSwitch();
			try
			{
				string failure;
				string raw = RunHotspotPs(HotspotPowerScript, new string[] { "TRICKSTER_POWER" }, new string[] { on ? "1" : "0" }, 14000, out failure);
				if (raw == null)
				{
					error = failure ?? "Windows не ответила за 14 секунд";
					return false;
				}
				Dictionary<string, string> map = ParseHotspotOutput(raw);
				if (map.ContainsKey("error"))
				{
					error = map["error"];
					return false;
				}
				if (!map.ContainsKey("ok"))
				{
					error = "Windows не подтвердила переключение";
					return false;
				}
				return true;
			}
			finally
			{
				EndHotspotPowerSwitch();
			}
		}

		/// <summary>Скорость канала Wi-Fi Direct с телефоном (Мбит/с) по адаптеру с адресом 192.168.137.1; 0 — неизвестно.
		/// Именно она ограничивает скорость интернета на телефоне: 26 Мбит/с на 2,4 ГГц против сотен на 5 ГГц.</summary>
		public static long HotspotLinkSpeedMbps()
		{
			try
			{
				IPAddress want = IPAddress.Parse("192.168.137.1");
				foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
				{
					if (ni.OperationalStatus != OperationalStatus.Up) continue;
					foreach (UnicastIPAddressInformation u in ni.GetIPProperties().UnicastAddresses)
					{
						if (u.Address.Equals(want))
						{
							long mbps = ni.Speed / 1000000L;
							return mbps > 0 ? mbps : 0;
						}
					}
				}
			}
			catch
			{
			}
			return 0;
		}

		private static string RunHotspotPs(string script, string[] envNames, string[] envValues, int timeoutMs, out string failure)
		{
			failure = null;
			try
			{
				string exe = Environment.SystemDirectory + "\\WindowsPowerShell\\v1.0\\powershell.exe";
				string full = "[Console]::OutputEncoding=[Text.Encoding]::UTF8; " + script;
				ProcessStartInfo psi = new ProcessStartInfo(exe);
				psi.Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
				psi.UseShellExecute = false;
				psi.CreateNoWindow = true;
				psi.RedirectStandardOutput = true;
				psi.RedirectStandardError = true;
				psi.StandardOutputEncoding = Encoding.UTF8;
				psi.StandardErrorEncoding = Encoding.UTF8;
				if (envNames != null)
				{
					for (int i = 0; i < envNames.Length; i++)
					{
						if (envValues != null && i < envValues.Length) psi.EnvironmentVariables[envNames[i]] = envValues[i] ?? "";
					}
				}
				using (Process process = Process.Start(psi))
				{
					if (process == null)
					{
						failure = "не удалось запустить Windows PowerShell";
						return null;
					}
					StringBuilder output = new StringBuilder();
					process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
					{
						if (e.Data != null)
						{
							lock (output) output.AppendLine(e.Data);
						}
					};
					process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { };
					process.BeginOutputReadLine();
					process.BeginErrorReadLine();
					if (!process.WaitForExit(timeoutMs))
					{
						try { process.Kill(); } catch { }
						failure = "Windows не ответила за " + (timeoutMs / 1000) + " секунд";
						return null;
					}
					process.WaitForExit();
					if (process.ExitCode != 0)
					{
						failure = "Windows вернула код " + process.ExitCode;
						return null;
					}
					lock (output) return output.ToString();
				}
			}
			catch
			{
				failure = "не удалось запустить Windows PowerShell";
				return null;
			}
		}

		internal static Dictionary<string, string> ParseHotspotOutput(string text)
		{
			Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			if (string.IsNullOrEmpty(text)) return map;
			foreach (string raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
			{
				int eq = raw.IndexOf('=');
				if (eq <= 0) continue;
				string key = raw.Substring(0, eq).Trim();
				if (key.Length == 0) continue;
				map[key] = raw.Substring(eq + 1);
			}
			return map;
		}
	}
}

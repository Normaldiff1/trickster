using System;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;

namespace Trickster
{
	// 2.31.14: прямые HTTPS-замеры в обход локального релея. При включённом релее DNS целевых хостов
	// подменяется на 127.0.0.1, поэтому обычный HttpWebRequest мерял бы релей, а не прямой путь.
	internal static partial class TricksterEngine
	{
		/// <summary>Целевой хост этого ПК, DNS которого сейчас перехватывает локальный релей.</summary>
		internal static bool LocalRelayCoversHost(string host)
		{
			if (!LocalRelayOn || string.IsNullOrEmpty(host))
			{
				return false;
			}
			return RelayTargetHost(host.TrimEnd('.').ToLowerInvariant());
		}

		/// <summary>
		/// Прямой HTTPS GET в обход локального релея: адрес — из ResolveHostDirect, подключение к IP с SNI и
		/// Host целевого хоста. warm=true — второй запрос на том же соединении (если сервер закрыл соединение
		/// или не дал длину тела — второй запрос идёт новым соединением). Время — до конца заголовков ответа.
		/// skipCertCheck=true — не проверять сертификат (замеры скорости), false — проверять (проба).
		/// </summary>
		internal static bool DirectHttpsGet(string url, int timeoutMs, bool warm, bool skipCertCheck, out int status, out double ms, out string error)
		{
			status = 0;
			ms = 0.0;
			error = null;
			Uri uri;
			if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
			{
				error = "не https";
				return false;
			}
			Stopwatch total = Stopwatch.StartNew();
			try
			{
				IPAddress[] ips = ResolveHostDirect(uri.Host, timeoutMs);
				IPAddress ip = null;
				if (ips != null)
				{
					foreach (IPAddress a in ips)
					{
						if (a.AddressFamily == AddressFamily.InterNetwork)
						{
							ip = a;
							break;
						}
					}
					if (ip == null && ips.Length > 0)
					{
						ip = ips[0];
					}
				}
				if (ip == null)
				{
					error = "DNS не разрешился";
					return false;
				}
				bool retryFresh = false;
				using (TcpClient tcp = new TcpClient(ip.AddressFamily))
				{
					IAsyncResult ar = tcp.BeginConnect(ip, uri.Port, null, null);
					int left = timeoutMs - (int)total.ElapsedMilliseconds;
					if (left < 100)
					{
						left = 100;
					}
					if (!ar.AsyncWaitHandle.WaitOne(left))
					{
						error = "таймаут";
						return false;
					}
					tcp.EndConnect(ar);
					tcp.NoDelay = true;
					left = timeoutMs - (int)total.ElapsedMilliseconds;
					if (left <= 0)
					{
						error = "таймаут";
						return false;
					}
					// дедлайн — общий на весь запрос (рукопожатие, запись, чтение заголовков и тела)
					tcp.ReceiveTimeout = left;
					tcp.SendTimeout = left;
					RemoteCertificateValidationCallback certCb = null;
					if (skipCertCheck)
					{
						certCb = delegate { return true; };
					}
					using (SslStream ssl = new SslStream(tcp.GetStream(), false, certCb))
					{
						ssl.ReadTimeout = left;
						ssl.WriteTimeout = left;
						// 2.31.18: рукопожатие ограничено общим дедлайном запроса (NIT DeepSeek): при таймауте закрываем сокет.
						IAsyncResult auth = ssl.BeginAuthenticateAsClient(uri.Host, null, SslProtocols.Tls11 | SslProtocols.Tls12, false, null, null);
						int handLeft = timeoutMs - (int)total.ElapsedMilliseconds;
						bool handDone = false;
						try
						{
							handDone = handLeft > 0 && auth.AsyncWaitHandle.WaitOne(handLeft);
						}
						finally
						{
							// 2.31.19: wait-handle асинхронного рукопожатия закрываем всегда (в т.ч. при таймауте)
							try
							{
								auth.AsyncWaitHandle.Close();
							}
							catch
							{
							}
						}
						if (!handDone)
						{
							error = "таймаут";
							tcp.Close();
							return false;
						}
						ssl.EndAuthenticateAsClient(auth);
						int afterHand = timeoutMs - (int)total.ElapsedMilliseconds;
						if (afterHand <= 0)
						{
							error = "таймаут";
							return false;
						}
						ssl.ReadTimeout = afterHand;
						ssl.WriteTimeout = afterHand;
						string path = string.IsNullOrEmpty(uri.PathAndQuery) ? "/" : uri.PathAndQuery;
						int code;
						double firstMs;
						if (!DirectHttpExchange(ssl, tcp, uri.Host, path, total, timeoutMs, warm, out code, out firstMs, out error))
						{
							// 2.31.14: первый ответ не получен или не переиспользуем (Connection: close, тело без
							// длины) — при warm второй запрос идёт свежим соединением в пределах общего дедлайна.
							if (!warm)
							{
								return false;
							}
							retryFresh = true;
						}
						else if (!warm)
						{
							status = code;
							ms = firstMs;
							return code > 0;
						}
						else
						{
							int code2;
							double secondMs;
							if (!DirectHttpExchange(ssl, tcp, uri.Host, path, total, timeoutMs, true, out code2, out secondMs, out error))
							{
								// соединение не переиспользуемо (сервер закрыл или тело без длины) — второй запрос новым соединением
								retryFresh = true;
							}
							else
							{
								status = code2;
								ms = secondMs;
								return code2 > 0;
							}
						}
					}
				}
				if (retryFresh)
				{
					int left2 = timeoutMs - (int)total.ElapsedMilliseconds;
					if (left2 < 200)
					{
						return false;
					}
					return DirectHttpsGet(url, left2, false, skipCertCheck, out status, out ms, out error);
				}
				return false;
			}
			catch (Exception ex)
			{
				error = ex.Message;
				return false;
			}
		}

		private static int FindHeaderEnd(byte[] buf, int len)
		{
			for (int i = 0; i + 3 < len; i++)
			{
				if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10)
				{
					return i + 4;
				}
			}
			return -1;
		}

		/// <summary>2.31.14: можно ли переиспользовать соединение после этого ответа (Connection: close — нет).</summary>
		internal static bool DirectResponseReusable(string head)
		{
			if (head == null)
			{
				return false;
			}
			foreach (string h in head.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
			{
				if (h.StartsWith("Connection:", StringComparison.OrdinalIgnoreCase) && h.IndexOf("close", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return false;
				}
			}
			return true;
		}

		private static bool DirectHttpExchange(SslStream ssl, TcpClient tcp, string host, string path, Stopwatch total, int timeoutMs, bool needReuse, out int code, out double elapsedMs, out string error)
		{
			code = 0;
			elapsedMs = 0.0;
			error = null;
			Stopwatch sw = Stopwatch.StartNew();
			string req = "GET " + path + " HTTP/1.1\r\nHost: " + host + "\r\nUser-Agent: Trickster/2.5\r\nAccept: */*\r\nConnection: keep-alive\r\n\r\n";
			byte[] rb = Encoding.ASCII.GetBytes(req);
			int left = timeoutMs - (int)total.ElapsedMilliseconds;
			if (left <= 0)
			{
				error = "таймаут";
				return false;
			}
			ssl.WriteTimeout = left;
			tcp.SendTimeout = left;
			ssl.Write(rb, 0, rb.Length);
			byte[] buf = new byte[16384];
			int totalRead = 0;
			int headEnd = -1;
			while (headEnd < 0)
			{
				left = timeoutMs - (int)total.ElapsedMilliseconds;
				if (left <= 0)
				{
					error = "таймаут";
					return false;
				}
				if (totalRead >= buf.Length)
				{
					error = "ответ слишком большой";
					return false;
				}
				ssl.ReadTimeout = left;
				tcp.ReceiveTimeout = left;
				int n = ssl.Read(buf, totalRead, buf.Length - totalRead);
				if (n <= 0)
				{
					error = "соединение закрыто";
					return false;
				}
				totalRead += n;
				headEnd = FindHeaderEnd(buf, totalRead);
			}
			string head = Encoding.ASCII.GetString(buf, 0, headEnd);
			int eol = head.IndexOf("\r\n", StringComparison.Ordinal);
			string line = (eol > 0) ? head.Substring(0, eol) : head;
			string[] parts = line.Split(' ');
			if (parts.Length >= 2)
			{
				int.TryParse(parts[1], out code);
			}
			sw.Stop();
			elapsedMs = sw.Elapsed.TotalMilliseconds;
			if (code <= 0)
			{
				error = "нет ответа";
				return false;
			}
			if (needReuse)
			{
				// тело дочитываем только для повторного запроса: соединение должно остаться пригодным
				int cl = -1;
				bool chunked = false;
				foreach (string h in head.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
				{
					if (h.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
					{
						int.TryParse(h.Substring(15).Trim(), out cl);
					}
					else if (h.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase) && h.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						chunked = true;
					}
				}
				if (!DirectResponseReusable(head))
				{
					error = "соединение закрыто";
					return false;
				}
				int have = totalRead - headEnd;
				if (cl >= 0)
				{
					int need = cl - have;
					byte[] body = new byte[8192];
					while (need > 0)
					{
						left = timeoutMs - (int)total.ElapsedMilliseconds;
						if (left <= 0)
						{
							error = "таймаут";
							return false;
						}
						ssl.ReadTimeout = left;
						tcp.ReceiveTimeout = left;
						int n = ssl.Read(body, 0, Math.Min(body.Length, need));
						if (n <= 0)
						{
							error = "тело не дочитано";
							return false;
						}
						need -= n;
					}
				}
				else if (chunked)
				{
					if (!DirectDrainChunked(ssl, tcp, buf, headEnd, totalRead, total, timeoutMs, out error))
					{
						return false;
					}
				}
				else if (code != 204 && code != 304)
				{
					error = "тело без длины";
					return false;
				}
			}
			return true;
		}

		private static bool DirectFill(SslStream ssl, TcpClient tcp, byte[] acc, ref int have, Stopwatch total, int timeoutMs, out string error)
		{
			error = null;
			int left = timeoutMs - (int)total.ElapsedMilliseconds;
			if (left <= 0)
			{
				error = "таймаут";
				return false;
			}
			if (have >= acc.Length)
			{
				error = "ответ слишком большой";
				return false;
			}
			ssl.ReadTimeout = left;
			tcp.ReceiveTimeout = left;
			int n = ssl.Read(acc, have, acc.Length - have);
			if (n <= 0)
			{
				error = "соединение закрыто";
				return false;
			}
			have += n;
			return true;
		}

		private static int DirectFindCrlf(SslStream ssl, TcpClient tcp, byte[] acc, ref int have, int pos, Stopwatch total, int timeoutMs, out string error)
		{
			error = null;
			while (true)
			{
				for (int i = pos; i + 1 < have; i++)
				{
					if (acc[i] == 13 && acc[i + 1] == 10)
					{
						return i;
					}
				}
				if (!DirectFill(ssl, tcp, acc, ref have, total, timeoutMs, out error))
				{
					return -1;
				}
			}
		}

		// Дочитать тело ответа в chunked-кодировке (размер — hex, данные + CRLF, завершающий 0-чанк и трейлеры).
		private static bool DirectDrainChunked(SslStream ssl, TcpClient tcp, byte[] buf, int start, int len, Stopwatch total, int timeoutMs, out string error)
		{
			error = null;
			byte[] acc = new byte[16384];
			int have = len - start;
			if (have > acc.Length)
			{
				error = "ответ слишком большой";
				return false;
			}
			Buffer.BlockCopy(buf, start, acc, 0, have);
			int pos = 0;
			while (true)
			{
				int eol = DirectFindCrlf(ssl, tcp, acc, ref have, pos, total, timeoutMs, out error);
				if (eol < 0)
				{
					return false;
				}
				string line = Encoding.ASCII.GetString(acc, pos, eol - pos);
				pos = eol + 2;
				int semi = line.IndexOf(';');
				if (semi >= 0)
				{
					line = line.Substring(0, semi);
				}
				int size;
				if (!int.TryParse(line.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out size) || size < 0)
				{
					error = "плохой chunked";
					return false;
				}
				if (size == 0)
				{
					break;
				}
				// 2.31.14: размер чанка больше буфера (или переполнил бы int) — не читаем дальше
				if (size > acc.Length - 2)
				{
					error = "ответ слишком большой";
					return false;
				}
				int need = size + 2;
				while (true)
				{
					int avail = have - pos;
					if (avail >= need)
					{
						pos += need;
						break;
					}
					int rest = avail;
					if (rest > 0)
					{
						Buffer.BlockCopy(acc, pos, acc, 0, rest);
					}
					have = rest;
					pos = 0;
					if (have >= acc.Length)
					{
						error = "ответ слишком большой";
						return false;
					}
					if (!DirectFill(ssl, tcp, acc, ref have, total, timeoutMs, out error))
					{
						return false;
					}
				}
				int remain = have - pos;
				if (remain > 0)
				{
					Buffer.BlockCopy(acc, pos, acc, 0, remain);
				}
				have = remain;
				pos = 0;
			}
			// трейлеры до пустой строки
			while (true)
			{
				int eol = DirectFindCrlf(ssl, tcp, acc, ref have, pos, total, timeoutMs, out error);
				if (eol < 0)
				{
					return false;
				}
				bool empty = (eol == pos);
				pos = eol + 2;
				if (empty)
				{
					return true;
				}
				int remain = have - pos;
				if (remain > 0)
				{
					Buffer.BlockCopy(acc, pos, acc, 0, remain);
				}
				have = remain;
				pos = 0;
			}
		}
	}
}

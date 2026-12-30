using System;
using System.Collections.Generic;
using System.Threading;

namespace Trickster
{
	internal static partial class TricksterEngine
	{
		// Этап 2 (2.31.5): успех приёма — не первый байт сервера, а пошедший поток.
		// Сервер ответил (рукопожатие), но клиент так и не получил данных и замолчал — это отказ, а не успех.
		// Выключатель в реестре: StreamConfirm (1 — по умолчанию, 0 — прежнее поведение по первому ответу).
		internal static volatile bool StreamConfirmOn = true;

		// Сколько байт приложения от сервера считаем «поток пошёл»
		private const int StreamOkBytes = 8192;

		// Ответ, закрытый сервером (FIN) с таким объёмом, тоже считается пошедшим (маленькие ответы без Content-Length)
		private const int StreamFinMinBytes = 1024;

		private const int StreamWindowMs = 3000;

		private const int StreamIdleMs = 1500;

		// Признак вставшего потока — ретрансмиссии одного и того же сегмента клиента (upload и новые запросы не в счёт)
		private const int StreamStallRetrans = 2;

		private const int StreamStallDedupeMs = 5000;

		// Если другой поток того же хоста только что подтвердился — его stall не повод менять приём
		private const int StreamHostOkCooldownMs = 3000;

		private const int StreamTrackMax = 2048;

		private const int StreamTrackTtlSec = 30;

		// Признак TLS и «клиент ответил» живут на соединении, а не на потоке: после подтверждения потока
		// (удаления StreamFlow) следующие ответы того же TLS-соединения должны по-прежнему знать, что рукопожатие уже прошло
		private const int StreamConnMax = 2048;

		private const int StreamConnTtlSec = 60;

		// Массовые затыки: браузер после пробуждения открывает десятки соединений, и сеть моргает — потоки
		// встают сразу на многих хостах. Это не отказ приёма у хоста: приёмы не меняем и волну не копим.
		// ponytail: окно 10 с, 3 хоста, тишина 15 с; вынести в реестр, если понадобится другая чувствительность.
		private const int StallBurstMinHosts = 3;

		private const long StallBurstWindowMs = 10000L;

		private const long StallBurstQuietMs = 15000L;

		private static readonly object StallBurstLock = new object();

		private static readonly Dictionary<string, long> StallBurstHosts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

		private static long _stallBurstUntil;

		private sealed class StreamFlow
		{
			public string Host;

			// исходящее соединение самого релея: его исход в рейтинг пишет HandleRelayClient (один владелец учёта)
			public bool Relay;

			public int Port;

			public long FirstTicks;

			public long LastTicks;

			public long Bytes;

			// сервер начал с TLS-рукопожатия (0x16) — его байты не считаем, пока клиент не ответил после первого байта сервера
			public bool Tls;

			public bool TlsReady;

			public bool ServerSeen;

			public bool ClientSeen;

			// уже учтённые диапазоны seq (отсортированы, без пересечений): ретрансмиссии и перекрытия
			// не считаются дважды, а сегмент, пришедший раньше более позднего, добавляет свою непокрытую часть
			// (ревью DeepSeek 29.12.2026)
			public List<uint[]> ServerRanges;

			public List<uint[]> ClientRanges;

			// отправленные клиентом сегменты после ответа сервера: по ним видно, повторяется ли один и тот же сегмент
			public List<ClientSeg> ClientSegs;

			// сколько раз повторён один и тот же клиентский сегмент (максимум по сегментам) и какой именно
			public int MaxRepeat;

			public uint RepeatSeq;

			public bool Fin;

			public int Trick;

			// когда хост был отмечен обработанным (MarkDone): от этой метки считается TTFB для рейтинга приёмов
			public long HandledTicks;

			// заголовок ответа и Content-Length — свои у каждого потока (ответа): на keep-alive
			// следующий ответ начинается с нового заголовка и своей длины (ревью DeepSeek 29.12.2026)
			public byte[] Head;

			public int HeadLen;

			public bool HeadParsed;

			public long Want;

			// сборка заголовка по seq: сегменты могут прийти не по порядку, поэтому непоследовательные
			// фрагменты откладываются до закрытия пропуска (ревью Kimi и DeepSeek 29.12.2026)
			public bool HeadStartSet;

			public uint HeadStart;

			public List<HeadFrag> HeadPending;
		}

		// отложенный фрагмент заголовка ответа: смещение задаётся seq от начала ответа
		private sealed class HeadFrag
		{
			public uint Seq;

			public byte[] Data;
		}

		// отправленный клиентом сегмент: seq и длина, чтобы отличать ретрансмит того же сегмента от новых данных
		private sealed class ClientSeg
		{
			public uint Seq;

			public int Len;

			public int Repeats;
		}

		// состояние TLS на соединении (переживает подтверждение и удаление отдельного потока)
		private sealed class StreamConn
		{
			public bool Tls;

			public bool TlsReady;

			public long At;

			// уже виденные серверные диапазоны seq этого соединения: по ним отличаем продолжение
			// установленного TLS от нового рукопожатия на переиспользованном 4-tuple (MINOR DeepSeek 29.12.2026)
			public List<uint[]> Ranges;
		}

		internal sealed class StreamStall
		{
			public string Host;

			public long Bytes;

			public int ElapsedMs;

			public int Trick;

			public bool Relay;

			public int Repeats;

			public uint Seq;
		}

		private const int StreamStateTracked = 0;

		private const int StreamStateConfirmed = 1;

		private const int StreamStateShort = 2;

		private const int StreamStateStalled = 3;

		private static readonly Dictionary<string, StreamFlow> StreamFlows = new Dictionary<string, StreamFlow>(StringComparer.Ordinal);

		private static readonly Dictionary<string, StreamConn> StreamConns = new Dictionary<string, StreamConn>(StringComparer.Ordinal);

		// хост → когда по нему уже обработали «поток встал»: один stall на хост за окно, а не на каждый его поток
		private static readonly Dictionary<string, long> StreamStallAt = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

		// хост → когда поток этого хоста последний раз подтвердился (защита от устаревшего stall-события)
		private static readonly Dictionary<string, long> StreamHostOk = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

		private static bool _streamTracked;

		private static long _diagStreamOk;

		private static long _diagStreamStalled;

		private static long _diagStreamShort;

		public static long DiagStreamOk
		{
			get
			{
				return Interlocked.Read(ref _diagStreamOk);
			}
		}

		public static long DiagStreamStalled
		{
			get
			{
				return Interlocked.Read(ref _diagStreamStalled);
			}
		}

		public static long DiagStreamShort
		{
			get
			{
				return Interlocked.Read(ref _diagStreamShort);
			}
		}

		internal static int StreamTrackedCount
		{
			get
			{
				lock (Sync)
				{
					return StreamFlows.Count;
				}
			}
		}

		// вызывается под lock (Sync)
		internal static void StreamReset()
		{
			StreamFlows.Clear();
			StreamConns.Clear();
			StreamStallAt.Clear();
			StreamHostOk.Clear();
			_streamTracked = false;
			AckWatchReset();
			StallBurstReset();
		}

		// вызывается под lock (Sync) из RespLoop на каждый входящий TCP-пакет с данными или FIN
		internal static void StreamServer(string key, byte[] packet, int payloadOffset, int payloadBytes, bool fin, int clientPort, uint seq, long nowTicks)
		{
			if (!StreamConfirmOn)
			{
				return;
			}
			// калибровка гоняет свои пробные потоки под текущими приёмами — в статистику потока они не идут
			if (Calibrating)
			{
				return;
			}
			string host;
			if (!HandledHosts.TryGetValue(key, out host) || host == null || host.Length == 0)
			{
				return;
			}
			// фоновая проба пробует другой приём на том же хосте: её поток не подтверждает и не свергает рабочий приём
			if (IsProbeFlow(host, clientPort))
			{
				return;
			}
			StreamFlow fl;
			StreamConn conn;
			if (!StreamFlows.TryGetValue(key, out fl))
			{
				// FIN без единого байта сервера по этому потоку подтверждать нечего; соединение закрыто —
				// его TLS-состояние больше не нужно (переиспользованный 4-tuple начнёт с чистого листа)
				if (payloadBytes <= 0 && fin)
				{
					StreamConns.Remove(key);
					return;
				}
				if (StreamFlows.Count >= StreamTrackMax)
				{
					StreamFlows.Clear();
				}
				byte first = payloadBytes > 0 && packet != null ? packet[payloadOffset] : (byte)0;
				fl = new StreamFlow();
				fl.Host = host;
				fl.Trick = TrickOrDefault(host);
				fl.Relay = IsRelayLocalPort(clientPort);
				fl.Port = clientPort;
				fl.FirstTicks = nowTicks;
				fl.LastTicks = nowTicks;
				DateTime handledAt;
				if (HandledAt.TryGetValue(key, out handledAt))
				{
					fl.HandledTicks = handledAt.Ticks;
				}
				if (!StreamConns.TryGetValue(key, out conn))
				{
					if (StreamConns.Count >= StreamConnMax)
					{
						StreamConns.Clear();
					}
					conn = new StreamConn();
					conn.Tls = first == 0x16;
					StreamConns[key] = conn;
				}
				else if (first == 0x16)
				{
					if (!conn.Tls)
					{
						// открытый текст → TLS на том же 4-tuple (соединение переиспользовано) — прежние признаки не годятся
						conn.Tls = true;
						conn.TlsReady = false;
						if (conn.Ranges != null)
						{
							conn.Ranges.Clear();
						}
					}
					else if (conn.TlsReady && payloadBytes > 0 && packet != null && StreamTlsNewHandshake(conn, packet, payloadOffset, payloadBytes, seq, seq + (uint)payloadBytes))
					{
						// новое рукопожатие на переиспользованном 4-tuple после прежнего TLS без FIN/RST:
						// иначе байты рукопожатия считались бы данными (MINOR DeepSeek 29.12.2026)
						conn.TlsReady = false;
						if (conn.Ranges != null)
						{
							conn.Ranges.Clear();
						}
					}
					// иначе это продолжение уже установленного TLS (post-handshake NewSessionTicket/HelloRequest):
					// готовность не сбрасываем, иначе данные до следующего сегмента клиента не считались бы
				}
				else if (first != 0 && first != 0x17 && first != 0x15 && first != 0x14 && conn.Tls)
				{
					// открытый текст после TLS-соединения — тоже новый поток на переиспользованном 4-tuple
					conn.Tls = false;
					conn.TlsReady = false;
					if (conn.Ranges != null)
					{
						conn.Ranges.Clear();
					}
				}
				conn.At = nowTicks;
				fl.Tls = conn.Tls;
				fl.TlsReady = conn.TlsReady;
				fl.ServerRanges = new List<uint[]>();
				fl.ClientRanges = new List<uint[]>();
				StreamFlows[key] = fl;
			}
			else if (StreamConns.TryGetValue(key, out conn))
			{
				conn.At = nowTicks;
			}
			if (conn != null && conn.Tls && payloadBytes > 0)
			{
				if (conn.Ranges == null)
				{
					conn.Ranges = new List<uint[]>();
				}
				RangesMerge(conn.Ranges, seq, seq + (uint)payloadBytes);
			}
			if (payloadBytes > 0)
			{
				fl.ServerSeen = true;
				uint end = seq + (uint)payloadBytes;
				// только непокрытые (новые) байты: ретрансмиссии и перекрытия не считаются дважды,
				// а сегмент, пришедший раньше уже учтённого, добавляет свою непокрытую часть
				List<uint[]> gaps = RangesGaps(fl.ServerRanges, seq, end);
				int fresh = 0;
				for (int gi = 0; gi < gaps.Count; gi++)
				{
					fresh += (int)(gaps[gi][1] - gaps[gi][0]);
				}
				// заголовок ответа разбираем до оценки потока: короткий ответ с Content-Length и FIN в одном
				// пакете должен успеть узнать свою длину раньше, чем FIN закроет поток
				if (!fl.HeadParsed && packet != null)
				{
					HeadAppend(fl, gaps, packet, payloadOffset, seq);
					// «\r\n\r\n» в хвосте заголовка, пришедшем раньше начала, — ещё не разобранный заголовок:
					// ждём, пока окно начнётся с «HTTP/», иначе Content-Length теряется (ревью Kimi 29.12.2026)
					if (fl.HeadLen >= 2048 || (HeaderEnd(fl.Head, fl.HeadLen) > 0 && HeadLooksHttp(fl.Head, fl.HeadLen)))
					{
						fl.HeadParsed = true;
						fl.HeadPending = null;
						long want;
						if (TryParseContentLength(fl.Head, fl.HeadLen, out want) && want > 0)
						{
							fl.Want = want;
						}
					}
				}
				RangesMerge(fl.ServerRanges, seq, end);
				if (fresh > 0)
				{
					fl.LastTicks = nowTicks;
					// У TLS рукопожатие (сертификат и т.п.) — не полезные данные: не считаем его, пока клиент
					// не ответил после первого байта сервера (Finished/запрос). Без расшифровки точная граница
					// прикладных данных недоступна, а порог 8192 заведомо выше типичного рукопожатия.
					if (!fl.Tls || fl.TlsReady)
					{
						fl.Bytes += fresh;
					}
				}
			}
			if (fin)
			{
				fl.Fin = true;
			}
			_streamTracked = true;
			StreamEvaluate(key, fl, nowTicks);
		}

		// вызывается под lock (Sync) из TryPayload на каждый исходящий сегмент клиента с данными
		internal static void StreamClient(string key, int payloadBytes, uint seq, long nowTicks)
		{
			if (!_streamTracked || payloadBytes <= 0)
			{
				return;
			}
			StreamFlow fl;
			if (!StreamFlows.TryGetValue(key, out fl))
			{
				return;
			}
			// только после первого байта сервера: ClientHello/GET до ответа — не признак жизни потока
			if (!fl.ServerSeen)
			{
				return;
			}
			StreamConn conn;
			if (StreamConns.TryGetValue(key, out conn))
			{
				conn.At = nowTicks;
			}
			uint end = seq + (uint)payloadBytes;
			if (!fl.ClientSeen)
			{
				// первый сегмент клиента после ответа сервера: для TLS это Finished — с него считаем данные сервера
				fl.ClientSeen = true;
				RangesMerge(fl.ClientRanges, seq, end);
				if (fl.Tls)
				{
					fl.TlsReady = true;
					if (conn != null)
					{
						conn.TlsReady = true;
					}
				}
				RememberClientSeg(fl, seq, payloadBytes);
				return;
			}
			if (RangesGaps(fl.ClientRanges, seq, end).Count == 0)
			{
				// повтор уже отправленного диапазона — ретрансмит; считаем только повтор ТОГО ЖЕ сегмента:
				// разные сегменты, повторённые по разу, потоком вставшим не делают
				int repeats = RepeatClientSeg(fl, seq, payloadBytes);
				if (repeats > fl.MaxRepeat)
				{
					fl.MaxRepeat = repeats;
					fl.RepeatSeq = seq;
				}
			}
			else
			{
				RangesMerge(fl.ClientRanges, seq, end);
				RememberClientSeg(fl, seq, payloadBytes);
			}
		}

		// запомнить отправленный клиентом сегмент; старые записи вытесняются — их ретрансмиты уже не придут
		private static void RememberClientSeg(StreamFlow fl, uint seq, int len)
		{
			if (fl.ClientSegs == null)
			{
				fl.ClientSegs = new List<ClientSeg>();
			}
			if (fl.ClientSegs.Count >= 256)
			{
				fl.ClientSegs.RemoveAt(0);
			}
			ClientSeg seg = new ClientSeg();
			seg.Seq = seq;
			seg.Len = len;
			fl.ClientSegs.Add(seg);
		}

		// повтор диапазона: ищем тот же seq и длину (MINOR DeepSeek 29.12.2026: частичные ретрансмиты с тем же seq,
		// но другой длиной — не повтор одного сегмента); неизвестный (пересобранный) фрагмент записываем сами — его повтор тоже считается
		private static int RepeatClientSeg(StreamFlow fl, uint seq, int len)
		{
			if (fl.ClientSegs != null)
			{
				for (int i = 0; i < fl.ClientSegs.Count; i++)
				{
					if (fl.ClientSegs[i].Seq == seq && fl.ClientSegs[i].Len == len)
					{
						fl.ClientSegs[i].Repeats++;
						return fl.ClientSegs[i].Repeats;
					}
				}
			}
			if (fl.ClientSegs == null)
			{
				fl.ClientSegs = new List<ClientSeg>();
			}
			if (fl.ClientSegs.Count >= 256)
			{
				fl.ClientSegs.RemoveAt(0);
			}
			ClientSeg seg = new ClientSeg();
			seg.Seq = seq;
			seg.Len = len;
			seg.Repeats = 1;
			fl.ClientSegs.Add(seg);
			return 1;
		}

		// непокрытые отрезки [start,end) относительно уже учтённых диапазонов seq (отсортированы, без пересечений)
		private static List<uint[]> RangesGaps(List<uint[]> ranges, uint start, uint end)
		{
			List<uint[]> gaps = new List<uint[]>();
			uint cur = start;
			for (int i = 0; i < ranges.Count; i++)
			{
				uint rs = ranges[i][0];
				uint re = ranges[i][1];
				if ((int)(re - cur) <= 0)
				{
					continue;
				}
				if ((int)(rs - end) >= 0)
				{
					break;
				}
				if ((int)(rs - cur) > 0)
				{
					uint gapEnd = (int)(rs - end) < 0 ? rs : end;
					if ((int)(gapEnd - cur) > 0)
					{
						gaps.Add(new uint[] { cur, gapEnd });
					}
				}
				if ((int)(re - cur) > 0)
				{
					cur = re;
				}
				if ((int)(end - cur) <= 0)
				{
					break;
				}
			}
			if ((int)(cur - end) < 0)
			{
				gaps.Add(new uint[] { cur, end });
			}
			return gaps;
		}

		// добавить отрезок [start,end) в отсортированный набор, слив пересечения и стыки
		private static void RangesMerge(List<uint[]> ranges, uint start, uint end)
		{
			if (ranges.Count == 0)
			{
				ranges.Add(new uint[] { start, end });
				return;
			}
			uint ns = start;
			uint ne = end;
			bool inserted = false;
			List<uint[]> merged = new List<uint[]>(ranges.Count + 1);
			for (int i = 0; i < ranges.Count; i++)
			{
				uint rs = ranges[i][0];
				uint re = ranges[i][1];
				if ((int)(re - ns) < 0)
				{
					merged.Add(ranges[i]);
				}
				else if ((int)(rs - ne) > 0)
				{
					if (!inserted)
					{
						merged.Add(new uint[] { ns, ne });
						inserted = true;
					}
					merged.Add(ranges[i]);
				}
				else
				{
					if ((int)(rs - ns) < 0)
					{
						ns = rs;
					}
					if ((int)(re - ne) > 0)
					{
						ne = re;
					}
				}
			}
			if (!inserted)
			{
				merged.Add(new uint[] { ns, ne });
			}
			ranges.Clear();
			ranges.AddRange(merged);
		}

		// новое ли это TLS-рукопожатие на переиспользованном 4-tuple: ServerHello (тип 2) или запись
		// не из уже виденного потока записей; post-handshake NewSessionTicket (4) / HelloRequest (0) — не новое
		private static bool StreamTlsNewHandshake(StreamConn conn, byte[] packet, int payloadOffset, int payloadBytes, uint start, uint end)
		{
			if (payloadBytes >= 6 && packet[payloadOffset] == 0x16)
			{
				byte hs = packet[payloadOffset + 5];
				if (hs == 2)
				{
					return true;
				}
				if (hs == 4 || hs == 0)
				{
					return false;
				}
			}
			if (conn.Ranges == null || conn.Ranges.Count == 0)
			{
				return false;
			}
			if (RangesGaps(conn.Ranges, start, end).Count == 0)
			{
				return false;
			}
			uint maxEnd = conn.Ranges[conn.Ranges.Count - 1][1];
			return (int)(start - maxEnd) != 0;
		}

		// вызвать под lock (Sync): добавить новые байты ответа в заголовок по порядку seq.
		// Фрагмент, пришедший с пропуском, откладывается — в том числе фрагмент раньше собранного окна:
		// когда придёт недостающая часть и окно сдвинется влево, отложенные фрагменты допишутся к началу
		// (ревью Kimi и DeepSeek 29.12.2026)
		private static void HeadAppend(StreamFlow fl, List<uint[]> gaps, byte[] packet, int payloadOffset, uint seq)
		{
			if (fl.Head == null)
			{
				fl.Head = new byte[2048];
			}
			if (!fl.HeadStartSet)
			{
				fl.HeadStartSet = true;
				fl.HeadStart = seq;
			}
			for (int gi = 0; gi < gaps.Count; gi++)
			{
				uint gs = gaps[gi][0];
				uint ge = gaps[gi][1];
				int rel = (int)(gs - fl.HeadStart);
				int relEnd = (int)(ge - fl.HeadStart);
				if (relEnd <= 0)
				{
					if (relEnd < 0)
					{
						// фрагмент целиком раньше собранного окна и не стыкуется с ним — откладываем до закрытия пропуска
						HeadDefer(fl, packet, payloadOffset, seq, gs, ge);
						continue;
					}
					// стык с началом окна: дописываем фрагмент слева
					int room = 2048 - fl.HeadLen;
					if (room <= 0)
					{
						continue;
					}
					int delta = -rel;
					if (delta > room)
					{
						// окно почти полно — берём только ближайшие к окну байты
						Buffer.BlockCopy(fl.Head, 0, fl.Head, room, fl.HeadLen);
						Buffer.BlockCopy(packet, payloadOffset + (int)(gs - seq) + (delta - room), fl.Head, 0, room);
						fl.HeadStart = fl.HeadStart - (uint)room;
						fl.HeadLen += room;
					}
					else
					{
						Buffer.BlockCopy(fl.Head, 0, fl.Head, delta, fl.HeadLen);
						Buffer.BlockCopy(packet, payloadOffset + (int)(gs - seq), fl.Head, 0, delta);
						fl.HeadStart = gs;
						fl.HeadLen += delta;
					}
					HeadDrain(fl);
					continue;
				}
				if (rel > fl.HeadLen)
				{
					// пришло позже пропущенного места — откладываем
					HeadDefer(fl, packet, payloadOffset, seq, gs, ge);
					continue;
				}
				// перекрытие/стык с окном: уже собранную часть пропускаем, остальное дописываем
				int skip = fl.HeadLen - rel;
				int take = (int)(ge - gs) - skip;
				int space = 2048 - fl.HeadLen;
				if (take > space)
				{
					take = space;
				}
				if (take > 0)
				{
					Buffer.BlockCopy(packet, payloadOffset + (int)(gs - seq) + skip, fl.Head, fl.HeadLen, take);
					fl.HeadLen += take;
				}
				HeadDrain(fl);
			}
		}

		// отложить фрагмент заголовка (не больше 16; хвост за пределами окна 2048 Б не нужен)
		private static void HeadDefer(StreamFlow fl, byte[] packet, int payloadOffset, uint seq, uint gs, uint ge)
		{
			uint limit = fl.HeadStart + 2048u;
			if ((int)(gs - limit) >= 0)
			{
				return;
			}
			if ((int)(ge - limit) > 0)
			{
				ge = limit;
			}
			if (fl.HeadPending == null)
			{
				fl.HeadPending = new List<HeadFrag>();
			}
			if (fl.HeadPending.Count >= 16)
			{
				return;
			}
			byte[] data = new byte[(int)(ge - gs)];
			Buffer.BlockCopy(packet, payloadOffset + (int)(gs - seq), data, 0, data.Length);
			HeadFrag frag = new HeadFrag();
			frag.Seq = gs;
			frag.Data = data;
			fl.HeadPending.Add(frag);
		}

		// дописать/дописать слева отложенные фрагменты, стыкующиеся с собранным окном заголовка
		private static void HeadDrain(StreamFlow fl)
		{
			if (fl.HeadPending == null)
			{
				return;
			}
			bool progress = true;
			while (progress && fl.HeadPending.Count > 0)
			{
				progress = false;
				for (int i = 0; i < fl.HeadPending.Count; i++)
				{
					HeadFrag frag = fl.HeadPending[i];
					int rel = (int)(frag.Seq - fl.HeadStart);
					int relEnd = rel + frag.Data.Length;
					if (relEnd < 0)
					{
						// всё ещё раньше окна с пропуском — ждём закрытия пропуска
						continue;
					}
					if (relEnd == 0)
					{
						// стык с началом окна: дописываем фрагмент слева
						int room = 2048 - fl.HeadLen;
						if (room <= 0)
						{
							fl.HeadPending.RemoveAt(i);
							i--;
							continue;
						}
						int take = frag.Data.Length < room ? frag.Data.Length : room;
						Buffer.BlockCopy(fl.Head, 0, fl.Head, take, fl.HeadLen);
						Buffer.BlockCopy(frag.Data, frag.Data.Length - take, fl.Head, 0, take);
						fl.HeadStart = fl.HeadStart - (uint)take;
						fl.HeadLen += take;
						fl.HeadPending.RemoveAt(i);
						i--;
						progress = true;
						continue;
					}
					if (rel > fl.HeadLen)
					{
						continue;
					}
					int skip = fl.HeadLen - rel;
					int n = frag.Data.Length - skip;
					if (n > 0)
					{
						int room2 = 2048 - fl.HeadLen;
						if (n > room2)
						{
							n = room2;
						}
						if (n > 0)
						{
							Buffer.BlockCopy(frag.Data, skip, fl.Head, fl.HeadLen, n);
							fl.HeadLen += n;
							progress = true;
						}
					}
					// фрагмент либо целиком учтён, либо упёрся в предел окна — больше не нужен
					fl.HeadPending.RemoveAt(i);
					i--;
				}
			}
		}

		// конец заголовков HTTP в начале ответа (0 — не найден)
		private static int HeaderEnd(byte[] head, int len)
		{
			if (head == null || len <= 0)
			{
				return 0;
			}
			int n = len < head.Length ? len : head.Length;
			for (int i = 0; i + 3 < n; i++)
			{
				if (head[i] == 13 && head[i + 1] == 10 && head[i + 2] == 13 && head[i + 3] == 10)
				{
					return i + 4;
				}
			}
			return 0;
		}

		// начинается ли собранное окно с HTTP-ответа
		private static bool HeadLooksHttp(byte[] head, int len)
		{
			return head != null && len >= 5 && head[0] == 'H' && head[1] == 'T' && head[2] == 'T' && head[3] == 'P' && head[4] == '/';
		}

		// вызывается под lock (Sync); возвращает 0 — поток ещё не решён, 1 — подтверждён, 2 — закрыт без подтверждения, 3 — встал
		private static int StreamEvaluate(string key, StreamFlow fl, long nowTicks)
		{
			bool ok = fl.Bytes >= StreamOkBytes;
			if (!ok && fl.Bytes > 0 && fl.Want > 0)
			{
				// Want — длина тела, а Bytes — весь payload сервера: вычитаем заголовки ответа
				long body = fl.Bytes;
				int hdr = HeaderEnd(fl.Head, fl.HeadLen);
				if (hdr > 0)
				{
					body -= hdr;
				}
				if (body >= fl.Want)
				{
					ok = true;
				}
			}
			if (!ok && fl.Fin && fl.Bytes >= StreamFinMinBytes)
			{
				ok = true;
			}
			if (ok)
			{
				StreamFlows.Remove(key);
				if (fl.Fin)
				{
					// соединение закрыто FIN — его TLS-состояние больше не нужно
					StreamConns.Remove(key);
				}
				if (StreamFlows.Count == 0)
				{
					_streamTracked = false;
				}
				Interlocked.Increment(ref _diagStreamOk);
				StrategyState.RemoveFailChain(fl.Host);
				StreamHostOk[fl.Host] = nowTicks;
				if (StreamHostOk.Count > 512)
				{
					StreamHostOk.Clear();
				}
				// 2.31.10: пассивный исход — успех потока с TTFB, скоростью и временем жизни (рейтинг приёмов);
				// поток релея учитывает HandleRelayClient, чтобы одна сессия не считалась дважды
				if (!fl.Relay && !IsRelayLocalPort(fl.Port))
				{
					try
					{
						long lifeMs = (nowTicks - fl.FirstTicks) / 10000L;
						double ttfbMs = (fl.HandledTicks > 0 && fl.FirstTicks > fl.HandledTicks) ? (fl.FirstTicks - fl.HandledTicks) / 10000.0 : 0.0;
						double bps = lifeMs > 0 ? fl.Bytes * 1000.0 / lifeMs : 0.0;
						StrategyMetrics.NoteOutcome(LocalNet ?? "", fl.Host, fl.Trick, true, ttfbMs, bps, (double)lifeMs);
					}
					catch
					{
					}
				}
				return StreamStateConfirmed;
			}
			if (fl.Fin)
			{
				StreamFlows.Remove(key);
				StreamConns.Remove(key);
				if (StreamFlows.Count == 0)
				{
					_streamTracked = false;
				}
				Interlocked.Increment(ref _diagStreamShort);
				return StreamStateShort;
			}
			// поток встал: сервер не отдал ни байта прикладных данных, а клиент дважды повторил один и тот же сегмент.
			// Частично пришедшие данные (Bytes > 0) отказом приёма не считаются: клиент мог просто перестать читать
			// (буфер плеера, пауза загрузки), а повторы — быть потерей пакетов, не связанной с приёмом.
			if (fl.Bytes == 0 && nowTicks - fl.FirstTicks >= StreamWindowMs * 10000L && nowTicks - fl.LastTicks >= StreamIdleMs * 10000L && fl.MaxRepeat >= StreamStallRetrans)
			{
				StreamFlows.Remove(key);
				if (StreamFlows.Count == 0)
				{
					_streamTracked = false;
				}
				Interlocked.Increment(ref _diagStreamStalled);
				return StreamStateStalled;
			}
			return StreamStateTracked;
		}

		private static void StreamPruneConns(long nowTicks)
		{
			if (StreamConns.Count == 0)
			{
				return;
			}
			List<string> gone = null;
			foreach (KeyValuePair<string, StreamConn> item in StreamConns)
			{
				if (nowTicks - item.Value.At > StreamConnTtlSec * 10000000L)
				{
					if (gone == null)
					{
						gone = new List<string>();
					}
					gone.Add(item.Key);
				}
			}
			if (gone != null)
			{
				for (int i = 0; i < gone.Count; i++)
				{
					StreamConns.Remove(gone[i]);
				}
			}
		}

		// вызывается под lock (Sync) из StallLoop каждые ~900 мс; возвращает потоки, которые встали
		internal static List<StreamStall> StreamTick(long nowTicks)
		{
			if (!StreamConfirmOn)
			{
				// выключатель сняли на ходу — уже накопленные потоки больше не судим
				StreamFlows.Clear();
				StreamConns.Clear();
				StreamStallAt.Clear();
				StreamHostOk.Clear();
				_streamTracked = false;
				return null;
			}
			StreamPruneConns(nowTicks);
			if (!_streamTracked)
			{
				return null;
			}
			List<StreamStall> events = null;
			List<string> expired = null;
			List<string> keys = new List<string>(StreamFlows.Keys);
			for (int i = 0; i < keys.Count; i++)
			{
				string key = keys[i];
				StreamFlow fl;
				if (!StreamFlows.TryGetValue(key, out fl))
				{
					continue;
				}
				int state = StreamEvaluate(key, fl, nowTicks);
				if (state == StreamStateStalled)
				{
					if (events == null)
					{
						events = new List<StreamStall>();
					}
					StreamStall ev = new StreamStall();
					ev.Host = fl.Host;
					ev.Bytes = fl.Bytes;
					ev.Trick = fl.Trick;
					ev.Relay = fl.Relay || IsRelayLocalPort(fl.Port);
					long elapsed = nowTicks - fl.FirstTicks;
					ev.ElapsedMs = (int)(elapsed / 10000L);
					ev.Repeats = fl.MaxRepeat;
					ev.Seq = fl.RepeatSeq;
					events.Add(ev);
				}
				else if (state == StreamStateTracked && nowTicks - fl.FirstTicks > StreamTrackTtlSec * 10000000L)
				{
					if (expired == null)
					{
						expired = new List<string>();
					}
					expired.Add(key);
				}
			}
			if (expired != null)
			{
				for (int i = 0; i < expired.Count; i++)
				{
					StreamFlows.Remove(expired[i]);
				}
				if (StreamFlows.Count == 0)
				{
					_streamTracked = false;
				}
			}
			return events;
		}

		private static bool StreamStallRecent(string host, long nowTicks)
		{
			lock (Sync)
			{
				long last;
				return StreamStallAt.TryGetValue(host, out last) && nowTicks - last < StreamStallDedupeMs * 10000L;
			}
		}

		private static bool StreamHostRecentlyOk(string host, long nowTicks)
		{
			lock (Sync)
			{
				long okAt;
				return StreamHostOk.TryGetValue(host, out okAt) && nowTicks - okAt < StreamHostOkCooldownMs * 10000L;
			}
		}

		// отметить «этот stall обработан»; false — уже обработан недавно или хост только что подтвердился
		private static bool StreamClaimStall(string host, long nowTicks)
		{
			lock (Sync)
			{
				long last;
				if (StreamStallAt.TryGetValue(host, out last) && nowTicks - last < StreamStallDedupeMs * 10000L)
				{
					return false;
				}
				if (StreamHostOk.TryGetValue(host, out last) && nowTicks - last < StreamHostOkCooldownMs * 10000L)
				{
					return false;
				}
				if (StreamStallAt.Count >= 512)
				{
					StreamStallAt.Clear();
				}
				StreamStallAt[host] = nowTicks;
				return true;
			}
		}

		// снять отметку, если Failover не обработал событие (гонка, пустая сеть, исключение) — она не должна
		// подавлять следующий настоящий stall (NIT DeepSeek 29.12.2026)
		private static void StreamReleaseStall(string host, long claimedAt)
		{
			lock (Sync)
			{
				long last;
				if (StreamStallAt.TryGetValue(host, out last) && last == claimedAt)
				{
					StreamStallAt.Remove(host);
				}
			}
		}

		private static bool StallBurstActive(long nowTicks)
		{
			lock (StallBurstLock)
			{
				return nowTicks < _stallBurstUntil;
			}
		}

		// вызывается под lock (Sync) из StreamReset
		internal static void StallBurstReset()
		{
			lock (StallBurstLock)
			{
				StallBurstHosts.Clear();
				_stallBurstUntil = 0L;
			}
		}

		// вызывается из StallLoop вне lock (Sync): true — всю пачку событий этого тика подавляем как массовый затык
		internal static bool StallBurstBatch(List<StreamStall> stalls, List<AckStall> ackStalls, long nowTicks)
		{
			List<string> hosts = new List<string>();
			if (stalls != null)
			{
				for (int i = 0; i < stalls.Count; i++)
				{
					hosts.Add(stalls[i].Host);
				}
			}
			if (ackStalls != null)
			{
				for (int i = 0; i < ackStalls.Count; i++)
				{
					hosts.Add(ackStalls[i].Host);
				}
			}
			int count = 0;
			bool fresh = false;
			bool suppress = false;
			lock (StallBurstLock)
			{
				if (nowTicks < _stallBurstUntil)
				{
					count = StallBurstHosts.Count;
					suppress = true;
				}
				else
				{
					List<string> old = null;
					foreach (KeyValuePair<string, long> kv in StallBurstHosts)
					{
						if ((nowTicks - kv.Value) / 10000L > StallBurstWindowMs)
						{
							if (old == null)
							{
								old = new List<string>();
							}
							old.Add(kv.Key);
						}
					}
					if (old != null)
					{
						for (int i = 0; i < old.Count; i++)
						{
							StallBurstHosts.Remove(old[i]);
						}
					}
					for (int i = 0; i < hosts.Count; i++)
					{
						if (!string.IsNullOrEmpty(hosts[i]))
						{
							StallBurstHosts[hosts[i]] = nowTicks;
						}
					}
					count = StallBurstHosts.Count;
					if (count >= StallBurstMinHosts)
					{
						_stallBurstUntil = nowTicks + StallBurstQuietMs * 10000L;
						suppress = true;
						fresh = true;
					}
				}
			}
			if (fresh)
			{
				// накопленные отказы этих хостов не должны сложиться в волну
				ClearWaveFails();
				if (Log != null)
				{
					Log("Трикстер: затыки сразу на " + count + " хостах за 10 с — похоже на сбой сети, приём не меняю");
				}
			}
			return suppress;
		}

		// вызывается вне lock (Sync): обработка события «поток встал» — запись отказа и смена приёма
		internal static void StreamApplyStall(StreamStall s)
		{
			if (!StreamConfirmOn)
			{
				return;
			}
			if (s == null || s.Host == null || s.Host.Length == 0)
			{
				return;
			}
			string stallWhat = "поток не подтверждён (" + s.Bytes + " Б за " + s.ElapsedMs + " мс, повтор сегмента " + s.Repeats + " раз, seq " + s.Seq + ")";
			StallApply(s.Host, s.Trick, stallWhat, false, s.Relay);
		}

		// общий обработчик «поток встал» для подтверждения по потоку (StreamConfirm) и по ACK (AckWatch):
		// what — начало сообщения после «хост — »; quietOnMismatch — не логировать чужой отказ, если приём уже сменился
		internal static void StallApply(string host, int trick0, string what, bool quietOnMismatch, bool relayFlow)
		{
			long nowTicks = DateTime.UtcNow.Ticks;
			if (relayFlow)
			{
				// 2.31.19: поток самого релея приём не двигает — исход его сессии учитывает HandleRelayClient
				return;
			}
			if (StreamStallRecent(host, nowTicks) || StreamHostRecentlyOk(host, nowTicks))
			{
				return;
			}
			if (IsVoiceMediaHost(host))
			{
				if (StreamClaimStall(host, nowTicks) && Log != null)
				{
					Log("Трикстер: " + host + " — " + what + ", голос не трогаю");
				}
				return;
			}
			int trick = TrickOrDefault(host);
			if (trick != trick0)
			{
				// поток шёл под другим приёмом, а хост уже переключили (RST, релей, другая проба) — чужой отказ не записываем
				if (!quietOnMismatch && Log != null)
				{
					Log("Трикстер: " + host + " — " + what + ", приём уже сменился");
				}
				return;
			}
			if (trick == 2)
			{
				if (StreamClaimStall(host, nowTicks) && Log != null)
				{
					Log("Трикстер: " + host + " — " + what + ", хост без обхода");
				}
				return;
			}
			// отметку ставим только после всех проверок и только тому событию, которое реально двигает приём
			if (!StreamClaimStall(host, nowTicks))
			{
				return;
			}
			string net = LocalNet ?? "";
			// 2.31.10: обрыв потока — пассивный минус приёму (успехи и обрывы копятся с затуханием)
			try
			{
				StrategyMetrics.NoteOutcome(net, host, trick0, false, 0.0, 0.0, 0.0);
			}
			catch
			{
			}
			bool processed;
			try
			{
				// ожидаемый приём проверяется под тем же Gate, что и смена (MINOR Kimi 29.12.2026):
				// если между проверкой выше и Failover приём уже сменили — событие от прежнего приёма ничего не двигает
				processed = Failover(host, trick0);
			}
			catch
			{
				processed = false;
			}
			if (!processed)
			{
				StreamReleaseStall(host, nowTicks);
				if (Log != null)
				{
					Log("Трикстер: " + host + " — " + what + ", " + (net.Length == 0 ? "сеть не определена" : "приём уже сменился"));
				}
				return;
			}
			// отказ своей стратегии записываем только когда Failover подтвердил, что обрабатывался именно этот приём
			if (trick >= 100 && net.Length > 0 && string.Equals(net, LocalNet ?? "", StringComparison.Ordinal))
			{
				CustomStrategy own = CustomStrategies.Get(trick);
				if (own != null)
				{
					if (!CustomStrategies.ShouldRememberFail(own, host))
					{
						CustomStrategies.NoteHostFailed(own.Signature, host, net);
					}
					else
					{
						CustomStrategies.NoteFailed(own.Signature, net);
					}
				}
			}
			int after = TrickOrDefault(host);
			if (Log != null)
			{
				Log("Трикстер: " + host + " — " + what + (after != trick0 ? " → меняю приём" : " → приём не изменился"));
			}
		}
	}
}

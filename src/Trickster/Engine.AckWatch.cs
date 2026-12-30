using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Trickster
{
	internal static partial class TricksterEngine
	{
		// Этап 4 (2.31.8): быстрый сигнал отказа по ACK.
		// Клиент отправил данные, а сервер не подтверждает их дольше адаптивного порога (EWMA времени
		// до первого байта сервера × 3, 1.5–4 с) — поток встал, приём меняем сразу, не дожидаясь
		// ретрансмитов ClientHello или подтверждения по потоку.
		// Выключатель в реестре: AckWatch (1 — по умолчанию, 0 — выключено).
		internal static volatile bool AckWatchOn = true;

		// наблюдатель ACK реально открыт и поток AckLoop живёт; без него ACK-детектор молчит,
		// иначе данные клиента учитывались бы, а подтверждения никто не видел → ложные отказы
		internal static volatile bool AckWatchAvailable;

		private const int AckWatchMinMs = 1500;

		private const int AckWatchMaxMs = 4000;

		private const int AckWatchDefaultMs = 2000;

		private const double AckWatchTtfbFactor = 3.0;

		private const int AckWatchMaxFlows = 1024;

		private const int AckWatchTtlSec = 30;

		private const long AckWatchPendingTtlMs = 5000L;

		private const int AckWatchPendingMax = 256;

		private const int AckWatchTtfbMax = 512;

		private const int AckWatchTtfbSeenMax = 1024;

		private sealed class AckFlow
		{
			public string Host;

			public long HandledTicks;

			// приём, под которым шло соединение: запоминается один раз, чтобы ретрансмиты старого
			// соединения после смены приёма не валили уже новый приём
			public int Trick;

			// исходящее соединение самого релея: его исход в рейтинг пишет HandleRelayClient (один владелец учёта)
			public bool Relay;

			public int SrcPort;

			public uint StartSeq;

			public uint MaxSent;

			public uint MaxAck;

			public bool HasSent;

			public bool HasAck;

			public long UnackedSince;

			// событие по этому эпизоду уже выдано: ретрансмит того же сегмента его не повторяет,
			// новый эпизод — только после новых данных или нового ACK
			public bool Reported;

			public long LastTicks;
		}

		private sealed class AckTtfb
		{
			public double Ms;

			public long Ticks;
		}

		private sealed class AckPending
		{
			public uint Ack;

			public long Ticks;
		}

		internal sealed class AckStall
		{
			public string Host;

			public int Trick;

			public bool Relay;

			public int UnackedMs;

			public int UnackedBytes;

			public uint MaxAck;

			public uint MaxSent;
		}

		private static readonly Dictionary<string, AckFlow> AckFlows = new Dictionary<string, AckFlow>(StringComparer.Ordinal);

		// EWMA времени до первого байта сервера после ClientHello по сети и хосту (мс)
		private static readonly Dictionary<string, AckTtfb> AckHostTtfb = new Dictionary<string, AckTtfb>(StringComparer.OrdinalIgnoreCase);

		// ACK, пришедший раньше первого клиентского сегмента (AckLoop может опередить TryPayload)
		private static readonly Dictionary<string, AckPending> AckPendingAcks = new Dictionary<string, AckPending>(StringComparer.Ordinal);

		// по какому HandledAt уже снят TTFB (один замер на обработанный запрос/соединение)
		private static readonly Dictionary<string, long> AckTtfbSeen = new Dictionary<string, long>(StringComparer.Ordinal);

		private static IntPtr _ackHandle = IntPtr.Zero;

		private static Thread _ackThread;

		// вызывается под lock (Sync) из StreamReset
		internal static void AckWatchReset()
		{
			AckFlows.Clear();
			AckHostTtfb.Clear();
			AckPendingAcks.Clear();
			AckTtfbSeen.Clear();
		}

		private static string AckTtfbKey(string host)
		{
			string localNet = LocalNet;
			return ((localNet != null) ? localNet : "") + "|" + host;
		}

		// вызывается под lock (Sync) из StreamServer при первом ответе сервера на новом соединении
		internal static void AckWatchNoteTtfb(string host, double ms)
		{
			if (!AckWatchOn || !AckWatchAvailable || string.IsNullOrEmpty(host) || ms < 0.0 || ms > 10000.0)
			{
				return;
			}
			string key = AckTtfbKey(host);
			AckTtfb prev;
			if (AckHostTtfb.TryGetValue(key, out prev))
			{
				prev.Ms = prev.Ms * 0.75 + ms * 0.25;
				prev.Ticks = DateTime.UtcNow.Ticks;
			}
			else
			{
				prev = new AckTtfb();
				prev.Ms = ms;
				prev.Ticks = DateTime.UtcNow.Ticks;
				AckHostTtfb[key] = prev;
			}
			while (AckHostTtfb.Count > AckWatchTtfbMax)
			{
				string oldest = null;
				long oldestTicks = long.MaxValue;
				foreach (KeyValuePair<string, AckTtfb> kv in AckHostTtfb)
				{
					if (kv.Value.Ticks < oldestTicks)
					{
						oldestTicks = kv.Value.Ticks;
						oldest = kv.Key;
					}
				}
				if (oldest == null)
				{
					break;
				}
				AckHostTtfb.Remove(oldest);
			}
		}

		// вызывается под lock (Sync) из RespLoop на каждый входящий пакет сервера с данными по обработанному
		// потоку: учит TTFB (мс от MarkDone до первого байта сервера) независимо от StreamConfirm
		internal static void AckWatchServerData(string key, string host, int clientPort, long nowTicks)
		{
			if (!AckWatchOn || !AckWatchAvailable || Calibrating || string.IsNullOrEmpty(host))
			{
				return;
			}
			if (IsVoiceMediaHost(host) || IsProbeFlow(host, clientPort))
			{
				return;
			}
			DateTime handledAt;
			if (!HandledAt.TryGetValue(key, out handledAt))
			{
				return;
			}
			long handledTicks = handledAt.Ticks;
			long seen;
			if (AckTtfbSeen.TryGetValue(key, out seen) && seen == handledTicks)
			{
				return;
			}
			if (AckTtfbSeen.Count >= AckWatchTtfbSeenMax)
			{
				AckTtfbSeen.Clear();
			}
			AckTtfbSeen[key] = handledTicks;
			AckWatchNoteTtfb(host, (double)(nowTicks - handledTicks) / 10000.0);
		}

		// вызывается под lock (Sync) из MarkDone: новый обработанный запрос/соединение на этом ключе —
		// прежний учёт ACK закрываем, следующий сегмент клиента начнёт его заново уже с новым приёмом
		internal static void AckWatchOnHandled(string key)
		{
			if (AckWatchOn)
			{
				AckFlows.Remove(key);
				AckPendingAcks.Remove(key);
				AckTtfbSeen.Remove(key);
			}
		}

		// вызывается под lock (Sync) из TryPayload на каждый исходящий сегмент клиента с данными
		internal static void AckWatchClient(string key, int payloadBytes, uint seq, int srcPort, long nowTicks)
		{
			if (!AckWatchOn || !AckWatchAvailable || Calibrating || payloadBytes <= 0)
			{
				return;
			}
			string host;
			if (!HandledHosts.TryGetValue(key, out host) || host == null || host.Length == 0)
			{
				return;
			}
			if (IsVoiceMediaHost(host) || IsProbeFlow(host, srcPort))
			{
				return;
			}
			DateTime handledAt;
			long handledTicks = HandledAt.TryGetValue(key, out handledAt) ? handledAt.Ticks : 0L;
			// приём, под которым шло соединение, запоминаем в MarkDone (момент обработки), а не на первом
			// сегменте: иначе старое соединение после Failover получило бы новый приём и валило бы его
			int handledTrick;
			if (!HandledTrick.TryGetValue(key, out handledTrick))
			{
				handledTrick = TrickOrDefault(host);
			}
			uint end = seq + (uint)payloadBytes;
			AckFlow af;
			if (!AckFlows.TryGetValue(key, out af) || af.HandledTicks != handledTicks || !string.Equals(af.Host, host, StringComparison.OrdinalIgnoreCase))
			{
				if (AckFlows.Count >= AckWatchMaxFlows)
				{
					AckFlows.Clear();
				}
				af = new AckFlow();
				af.Host = host;
				af.HandledTicks = handledTicks;
				af.Trick = handledTrick;
				af.Relay = IsRelayLocalPort(srcPort);
				af.SrcPort = srcPort;
				af.StartSeq = seq;
				AckFlows[key] = af;
				// ACK сервера мог прийти раньше этого сегмента (AckLoop идёт в своём потоке) — подхватываем
				// только свежий и только подтверждающий часть именно этого сегмента
				AckPending pend;
				if (AckPendingAcks.TryGetValue(key, out pend))
				{
					AckPendingAcks.Remove(key);
					if (nowTicks - pend.Ticks <= AckWatchPendingTtlMs * 10000L && (int)(pend.Ack - seq) > 0 && (int)(pend.Ack - end) <= 0)
					{
						af.MaxAck = pend.Ack;
						af.HasAck = true;
					}
				}
			}
			af.LastTicks = nowTicks;
			bool grew = false;
			if (!af.HasSent || (int)(end - af.MaxSent) > 0)
			{
				af.MaxSent = end;
				af.HasSent = true;
				grew = true;
			}
			if (af.HasAck && (int)(af.MaxSent - af.MaxAck) <= 0)
			{
				af.UnackedSince = 0L;
				af.Reported = false;
				return;
			}
			if (grew)
			{
				// новые данные — новый эпизод, судить можно заново
				af.Reported = false;
			}
			if (af.UnackedSince == 0L && !af.Reported)
			{
				af.UnackedSince = nowTicks;
			}
		}

		// вызывается под lock (Sync) на каждый ACK сервера по наблюдаемому потоку (из RespLoop и AckLoop)
		internal static void AckWatchServerAck(string key, uint ack, long nowTicks)
		{
			if (!AckWatchOn || !AckWatchAvailable)
			{
				return;
			}
			AckFlow af;
			if (!AckFlows.TryGetValue(key, out af))
			{
				// ACK раньше первого клиентского сегмента: запоминаем, если ключ вообще обработан движком
				if (HandledAt.ContainsKey(key))
				{
					if (AckPendingAcks.Count >= AckWatchPendingMax)
					{
						AckPendingAcks.Clear();
					}
					AckPending pend = new AckPending();
					pend.Ack = ack;
					pend.Ticks = nowTicks;
					AckPendingAcks[key] = pend;
				}
				return;
			}
			af.LastTicks = nowTicks;
			if (af.HasAck)
			{
				// старый/повторный ACK не откатывает уже подтверждённое
				if ((int)(ack - af.MaxAck) <= 0)
				{
					return;
				}
			}
			else if ((int)(ack - af.StartSeq) < 0)
			{
				// ACK меньше начала наблюдаемых данных — от прошлого соединения на том же 4-tuple
				return;
			}
			{
				af.MaxAck = ack;
				af.HasAck = true;
				af.Reported = false;
				if (af.HasSent)
				{
					if ((int)(af.MaxSent - af.MaxAck) <= 0)
					{
						af.UnackedSince = 0L;
					}
					else
					{
						// часть подтверждена, но не всё: оставшиеся байты отправлены не раньше этого ACK — отсчёт заново
						af.UnackedSince = nowTicks;
					}
				}
			}
		}

		private static int AckWatchThresholdMs(string host)
		{
			AckTtfb ttfb;
			if (host != null && AckHostTtfb.TryGetValue(AckTtfbKey(host), out ttfb))
			{
				double t = ttfb.Ms * AckWatchTtfbFactor;
				if (t < (double)AckWatchMinMs)
				{
					return AckWatchMinMs;
				}
				if (t > (double)AckWatchMaxMs)
				{
					return AckWatchMaxMs;
				}
				return (int)t;
			}
			return AckWatchDefaultMs;
		}

		// вызывается под lock (Sync) из StallLoop каждые ~900 мс; возвращает потоки, у которых сервер не подтверждает данные
		internal static List<AckStall> AckWatchTick(long nowTicks)
		{
			if (!AckWatchOn || !AckWatchAvailable)
			{
				// выключатель сняли на ходу — уже накопленное больше не судим
				AckFlows.Clear();
				AckPendingAcks.Clear();
				AckHostTtfb.Clear();
				AckTtfbSeen.Clear();
				return null;
			}
			if (AckFlows.Count == 0)
			{
				return null;
			}
			List<AckStall> events = null;
			List<string> expired = null;
			List<string> keys = new List<string>(AckFlows.Keys);
			for (int i = 0; i < keys.Count; i++)
			{
				string key = keys[i];
				AckFlow af;
				if (!AckFlows.TryGetValue(key, out af))
				{
					continue;
				}
				if (nowTicks - af.LastTicks > AckWatchTtlSec * 10000000L)
				{
					if (expired == null)
					{
						expired = new List<string>();
					}
					expired.Add(key);
					continue;
				}
				if (af.UnackedSince == 0L)
				{
					continue;
				}
				long elapsed = nowTicks - af.UnackedSince;
				int elapsedMs = (int)(elapsed / 10000L);
				if (elapsedMs < AckWatchThresholdMs(af.Host))
				{
					continue;
				}
				// одно событие на эпизод: следующий повод — только после новых неподтверждённых данных или ACK
				af.UnackedSince = 0L;
				af.Reported = true;
				uint from = af.HasAck ? af.MaxAck : af.StartSeq;
				int unacked = (int)(af.MaxSent - from);
				if (events == null)
				{
					events = new List<AckStall>();
				}
				AckStall ev = new AckStall();
				ev.Host = af.Host;
				ev.Trick = af.Trick;
				// 2.31.18: порт мог быть помечен релейным уже после создания записи (гонка релея) — проверяем и сейчас
				ev.Relay = af.Relay || IsRelayLocalPort(af.SrcPort);
				ev.UnackedMs = elapsedMs;
				ev.UnackedBytes = unacked > 0 ? unacked : 0;
				ev.MaxAck = af.MaxAck;
				ev.MaxSent = af.MaxSent;
				events.Add(ev);
			}
			if (expired != null)
			{
				for (int i = 0; i < expired.Count; i++)
				{
					AckFlows.Remove(expired[i]);
				}
			}
			return events;
		}

		// вызывается вне lock (Sync): событие «сервер не подтверждает данные клиента» → общий обработчик отказа
		internal static void AckApplyStall(AckStall s)
		{
			if (!AckWatchOn || !AckWatchAvailable || s == null || s.Host == null || s.Host.Length == 0)
			{
				return;
			}
			string what = "поток встал (ACK сервера не движется " + s.UnackedMs + " мс, не подтверждено " + s.UnackedBytes + " Б)";
			StallApply(s.Host, s.Trick, what, true, s.Relay);
		}

		private static void AckLoop()
		{
			try
			{
				byte[] array = new byte[65575];
				byte[] addr = new byte[80];
				while (Running)
				{
					uint readLen;
					if (!WinDivertRecv(_ackHandle, array, (uint)array.Length, out readLen, addr))
					{
						if (!Running)
						{
							break;
						}
						int lastWin32Error = Marshal.GetLastWin32Error();
						switch (lastWin32Error)
						{
						case 232:
							if (Log != null)
							{
								Log("Трикстер: наблюдатель ACK завершился");
							}
							return;
						default:
							if (Log != null)
							{
								Log("Трикстер: наблюдатель ACK, ошибка " + lastWin32Error);
							}
							return;
						case 122:
							break;
						}
						continue;
					}
					try
					{
						if (array[0] >> 4 != 4 || array[9] != 6)
						{
							continue;
						}
						int num = (array[0] & 0xF) * 4;
						if (num < 20 || readLen < num + 20)
						{
							continue;
						}
						int num2 = ((array[num + 12] >> 4) & 0xF) * 4;
						int num3 = num + num2;
						if (num2 < 20 || num3 < num + 20 || readLen < num3)
						{
							continue;
						}
						string text = ReverseFlowKey(array, (int)readLen);
						if (text == null)
						{
							continue;
						}
						uint ack = (uint)((array[num + 8] << 24) | (array[num + 9] << 16) | (array[num + 10] << 8) | array[num + 11]);
						long nowTicks = DateTime.UtcNow.Ticks;
						lock (Sync)
						{
							AckWatchServerAck(text, ack, nowTicks);
						}
					}
					catch
					{
					}
				}
			}
			finally
			{
				// наблюдатель умер (ошибка/останов движка): ACK больше не видны — детектор выключаем до нового старта
				AckWatchAvailable = false;
				lock (Sync)
				{
					AckFlows.Clear();
					AckPendingAcks.Clear();
					AckHostTtfb.Clear();
					AckTtfbSeen.Clear();
				}
			}
		}
	}
}

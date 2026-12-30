using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Trickster
{
    /// <summary>
    /// Пассивное обучение приёмов: пока движок работает, раз в 10 минут он проверяет
    /// один хост и по очереди пробует кандидатов. Сохранённый приём хоста при этом
    /// НЕ меняется — проба передаёт движку свой приём только для своего потока
    /// (`TricksterEngine.BeginProbe` + `ProbeTrickFor`). Найденное складывается в
    /// engine-candidates.txt (снимок состояния StrategyState) и используется, когда
    /// реактивный откат реально упрётся в отказ.
    ///
    /// Лимиты: не чаще раза в 10 минут, не больше 400 проб в сутки (суточный счётчик — на запуск приложения), только IPv4.
    /// </summary>
    internal static class ShadowLearn
    {
        public const int IntervalMinutes = 10;
        public const int DayBudget = 400;

        /// <summary>Тумблер «Фоновое обучение альтернатив» (по умолчанию выключен).</summary>
        public static bool Enabled;

        private static DateTime _lastRun = DateTime.MinValue;
        private static string _day = "";
        private static int _used;

        internal static string DirOverride
        {
            get { return StrategyState.DirOverride; }
            set { StrategyState.DirOverride = value; }
        }

        public static int UsedToday
        {
            get
            {
                lock (BudgetGate)
                {
                    RollLocked(DateTime.Now);
                    return _used;
                }
            }
        }

        /// <summary>Пора ли по интервалу и бюджету (без учёта тумблера и запущенного движка).</summary>
        internal static bool Due(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                if (_used >= DayBudget) return false;
                if (_lastRun != DateTime.MinValue && (now - _lastRun).TotalMinutes < IntervalMinutes) return false;
                return true;
            }
        }

        /// <summary>Пора ли запускать очередную пробу.</summary>
        public static bool ShouldRun(DateTime now)
        {
            if (!Enabled || !TricksterEngine.Running) return false;
            return Due(now);
        }

        private static readonly object BudgetGate = new object();

        /// <summary>Отметить проход (начало серии проб). Бюджет тратится только на NoteProbe.</summary>
        public static void NoteRun(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                _lastRun = now;
            }
        }

        /// <summary>Остаток проб на сегодня: бюджет считается по фактическим TLS-пробам, а не по проходам.</summary>
        public static int ProbesLeft(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                return DayBudget - _used;
            }
        }

        /// <summary>Учесть одну фактическую пробу (проверка и списание под одним замком).</summary>
        public static bool NoteProbe(DateTime now)
        {
            lock (BudgetGate)
            {
                RollLocked(now);
                if (_used >= DayBudget) return false;
                _used++;
                return true;
            }
        }

        private static void RollLocked(DateTime now)
        {
            string day = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (day != _day) { _day = day; _used = 0; }
        }

        /// <summary>Новая сессия движка — сбрасывается только интервал; суточный счётчик проб сохраняется до смены даты.</summary>
        public static void ResetSession()
        {
            lock (BudgetGate) { _lastRun = DateTime.MinValue; }
        }

        /// <summary>Запомнить кандидата (сеть|host|приём|дата). Повтор не дублируется, файл
        /// ограничен 500 строками. Пустая сеть — не запоминаем: иначе кандидат «переедет»
        /// в другую сеть.</summary>
        public static bool AddCandidate(string host, int trick, string net)
        {
            return StrategyState.AddCandidate(host, trick, net);
        }

        /// <summary>Донести несохранённые изменения и перечитать состояние с диска (вызывать из UI/фонового обучения, не из пакетного пути).</summary>
        public static void Reload()
        {
            StrategyState.FlushAndLoad();
        }

        /// <summary>Кандидаты для хоста в этой сети по порядку записи; пусто — ничего не найдено.
        /// Только память: в пакетном пути никаких File.*.</summary>
        public static int[] CandidatesFor(string host, string net)
        {
            return StrategyState.CandidatesFor(host, net);
        }

        /// <summary>Сколько разных кандидатов накоплено (для отчёта).</summary>
        public static int Count()
        {
            return StrategyState.CandidateCount();
        }
    }
}

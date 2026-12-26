using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Trickster
{
    /// <summary>
    /// Журнал отказов движка: engine-fallbacks.csv (time;reason). Показывается в карточке
    /// «Трикстер» («последний откат») и пишется в engine-report.txt. Учёт 7-дневной приёмки
    /// убран (она пройдена); остался только счётчик отказов за текущие сутки и сам журнал.
    /// </summary>
    internal static class EngineFallback
    {
        private static readonly object Gate = new object();
        private static readonly object LogGate = new object();
        private static int _count;
        private static string _day = "";

        /// <summary>Отказов движка за текущие сутки.</summary>
        public static int Count
        {
            get
            {
                lock (Gate)
                {
                    RollDay(DateTime.Now);
                    return _count;
                }
            }
        }

        private static void RollDay(DateTime now)
        {
            string text = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!string.Equals(_day, text, StringComparison.Ordinal))
            {
                _day = text;
                _count = 0;
            }
        }

        /// <summary>Зафиксировать отказ движка (приём не подошёл или движок не поднялся).</summary>
        public static void Note(string reason)
        {
            lock (Gate)
            {
                RollDay(DateTime.Now);
                _count++;
            }
            AppendFallback(reason);
        }

        private static void AppendFallback(string reason)
        {
            try
            {
                lock (LogGate)
                {
                    string dir = TricksterEngine.DataDir;
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "engine-fallbacks.csv");
                    bool create = !File.Exists(path) || new FileInfo(path).Length == 0;
                    StringBuilder sb = new StringBuilder();
                    if (create)
                    {
                        sb.AppendLine("time;reason");
                    }
                    string why = (reason ?? "").Replace(';', ',').Replace('\r', ' ').Replace('\n', ' ');
                    sb.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ";" + why);
                    File.AppendAllText(path, sb.ToString(), new UTF8Encoding(false));
                }
            }
            catch
            {
                // журнал — вспомогательный: его сбой не должен влиять на обход
            }
        }
    }
}

// ── Страница «Инструкция»: короткое объяснение для первого запуска ───────────
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.IO;

namespace Trickster
{
    internal sealed partial class MainForm
    {
        private static Font _stepNumFont;   // один на все шаги: иначе пять шрифтов не освобождаются

        private void BuildHelpPage()
        {
            Panel p = NewPage("help");
            Ui.Header(p, "Инструкция", "Что делать в первый раз и куда смотреть, если что-то не открывается.");

            // Ширины карточек при создании совпадают с расчётом p.Layout при 96 DPI:
            // от них зависит перенос текста, а значит и высота, посчитанная в Step/Bullet.
            Panel start = Ui.Card(p, Pad, 84, 702, 176);
            Ui.Label(start, "ПЕРВЫЙ ЗАПУСК", Theme.Micro, Theme.Dim, 16, 10, 400, 18);
            int sy = 30;
            sy += Step(start, 1, sy, "Запустите программу от имени администратора — без этого Windows не даст ей работать с сетевыми пакетами.") + 4;
            sy += Step(start, 2, sy, "Движок включается кнопкой питания внизу страницы «Поток» или с клавиатуры: Ctrl+Alt+Z.") + 4;
            sy += Step(start, 3, sy, "Откройте YouTube и Discord. Если они работают — больше ничего настраивать не нужно.") + 4;
            sy += Step(start, 4, sy, "Клик по строке с приёмом (или ↑ ↓ и Enter, когда лента в фокусе) открывает карточку в «Приёмах».") + 4;
            Step(start, 5, sy, "Свернуть можно в трей крестиком: движок продолжит работать в фоне.");

            Panel toggles = Ui.Card(p, Pad, 272, 343, 212);
            Ui.Label(toggles, "ТУМБЛЕРЫ ДВИЖКА", Theme.Micro, Theme.Dim, 16, 10, 360, 18);
            int ty = 32;
            ty += Bullet(toggles, 16, ty, 311, "«Подавление RST» — гасит подброшенные сбросы.") + 5;
            ty += Bullet(toggles, 16, ty, 311, "«Портить TCP-сумму» — имитация с неверной суммой.") + 5;
            ty += Bullet(toggles, 16, ty, 311, "«Параметры имитации…» — ack, TSval, заготовка.") + 5;
            ty += Bullet(toggles, 16, ty, 311, "«Подстройка TTL» — подбор TTL для приёма.") + 5;
            ty += Bullet(toggles, 16, ty, 311, "«MD5-подпись» — метка MD5 в имитации.") + 5;
            ty += Bullet(toggles, 16, ty, 311, "«Фоновое обучение» — ищет запасные приёмы.") + 5;
            Bullet(toggles, 16, ty, 311, "«UDP неизвестных/игр» — имитация UDP к целям.");

            Panel where = Ui.Card(p, Pad + 420, 272, 343, 212);
            Ui.Label(where, "С ЧЕГО НАЧАТЬ", Theme.Micro, Theme.Dim, 16, 10, 240, 18);
            int wy = 34;
            wy += Bullet(where, 16, wy, 311, "«Поток» — соединения, приёмы и скорость.") + 6;
            wy += Bullet(where, 16, wy, 311, "«Приёмы» — как работает выбранный приём.") + 6;
            wy += Bullet(where, 16, wy, 311, "«Движок» — переключатели и свои домены.") + 6;
            wy += Bullet(where, 16, wy, 311, "«Точка доступа» — интернет для телефона.") + 6;
            wy += Bullet(where, 16, wy, 311, "«Списки» — что обрабатывать.") + 6;
            wy += Bullet(where, 16, wy, 311, "«Диагностика», «Журнал» — проверка.") + 6;
            Bullet(where, 16, wy, 311, "«Все режимы Трикстера» — больше вариантов.");

            Panel ifbad = Ui.Card(p, Pad, 496, 454, 152);
            Ui.Label(ifbad, "ЕСЛИ САЙТ НЕ ОТКРЫВАЕТСЯ", Theme.Micro, Theme.Dim, 16, 10, 400, 18);
            int iy = 32;
            iy += Bullet(ifbad, 16, iy, 422, "1. «Проверка» → «Проверить сейчас»: проходит ли соединение.") + 6;
            iy += Bullet(ifbad, 16, iy, 422, "2. «Движок» → «Сбросить приёмы»: движок подберёт их заново.") + 6;
            iy += Bullet(ifbad, 16, iy, 422, "3. Добавь сайт в «Свои домены».") + 6;
            Bullet(ifbad, 16, iy, 422, "4. «Журнал»: почему приём не подошёл.");

            Panel data = Ui.Card(p, Pad + 472, 496, 232, 152);
            Ui.Label(data, "ГДЕ ЛЕЖАТ ДАННЫЕ", Theme.Micro, Theme.Dim, 16, 10, 200, 18);
            Ui.Label(data, "C:\\ProgramData\\Trickster", Theme.Body, Theme.Text, 16, 34, 200, 20);
            AccentButton open = new AccentButton("Открыть папку") { Size = new Size(148, 30), Location = new Point(16, 62) };
            open.Click += delegate { OpenDataFolder(); };
            data.Controls.Add(open);
            AccentButton diag = new AccentButton("Диагностика") { Size = new Size(148, 30), Location = new Point(16, 96) };
            diag.Click += delegate { ShowPage("diag"); };
            data.Controls.Add(diag);

            p.Layout += delegate
            {
                int cw = p.ClientSize.Width - Pad * 2;
                int right = 232;                       // правая колонка фиксированной ширины
                start.Width = cw;
                toggles.Width = Math.Max(280, (cw - 16) / 2);
                where.Location = new Point(toggles.Right + 16, where.Top);
                where.Width = Math.Max(200, cw - toggles.Width - 16);
                ifbad.Width = Math.Max(260, cw - right - 16);
                data.Location = new Point(Pad + cw - right, data.Top);
                data.Width = right;
            };
        }

        /// <summary>Шаг с номером: цифра акцентом, текст с отступом. Возвращает фактическую высоту шага.</summary>
        private int Step(Panel parent, int number, int y, string text)
        {
            int width = Math.Max(120, parent.Width - 60);
            int h = TextRenderer.MeasureText(text, Theme.Body, new Size(Math.Max(80, width - 4), 0), TextFormatFlags.WordBreak).Height + 4;
            Label n = Ui.Label(parent, number.ToString() + ".", Theme.Body, Theme.Accent, 16, y, 22, 20);
            if (_stepNumFont == null)
                _stepNumFont = new Font(Theme.Body.FontFamily, Theme.Body.Size, FontStyle.Bold);
            n.Font = _stepNumFont;
            Label t = Ui.Label(parent, text, Theme.Body, Theme.Text, 44, y, width, h);
            t.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            parent.Controls.Add(n);
            parent.Controls.Add(t);
            return h;
        }

        /// <summary>Пункт списка: точка акцентом, текст с переносом. Возвращает фактическую высоту пункта.</summary>
        private int Bullet(Panel parent, int x, int y, int width, string text)
        {
            int w = Math.Max(60, width - 10);
            int h = TextRenderer.MeasureText(text, Theme.Small, new Size(w, 0), TextFormatFlags.WordBreak).Height + 4;
            Label dot = Ui.Label(parent, "·", Theme.Body, Theme.Accent, x, y, 10, 20);
            Label t = Ui.Label(parent, text, Theme.Small, Theme.Text, x + 10, y, w, h);
            t.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            parent.Controls.Add(dot);
            parent.Controls.Add(t);
            return h;
        }

        private void OpenDataFolder()
        {
            try { Process.Start("explorer.exe", TricksterEngine.DataDir); }
            catch (Exception ex) { Append("Не удалось открыть папку данных: " + ex.Message, Theme.Err); }
        }
    }
}

<p align="center">
  <img src="docs/logo.png" width="128" alt="Логотип Trickster">
</p>

<h1 align="center">Trickster</h1>

<p align="center">
  <b>Русский</b> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <a href="https://github.com/Normaldiff1/trickster/releases/latest"><img src="https://img.shields.io/github/v/release/Normaldiff1/trickster?style=flat-square" alt="Последний релиз"></a>
  <a href="https://github.com/Normaldiff1/trickster/releases"><img src="https://img.shields.io/github/downloads/Normaldiff1/trickster/total?style=flat-square" alt="Скачивания"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/Normaldiff1/trickster?style=flat-square" alt="Лицензия MIT"></a>
  <a href="https://github.com/Normaldiff1/trickster"><img src="https://img.shields.io/github/languages/code-size/Normaldiff1/trickster?style=flat-square" alt="Размер кода"></a>
</p>

**Trickster** — компактная панель для Windows, которая управляет сетевым движком «Трикстер»: один исполняемый файл, тёмный интерфейс на русском языке и никаких установщиков.

Программа работает только на вашем компьютере. Она не является VPN, не шифрует трафик, не скрывает IP-адрес, не собирает статистику и не передаёт ваши данные: в сеть уходят только проверка обновлений, загрузка списков, DNS-запросы к публичным сервисам, проверки доступности узлов (TLS-пробы) и проба провайдера. Движок встроен в тот же `.exe`, а списки целей, приёмы и параметры можно менять прямо в окне.

Официальный источник сборок — этот репозиторий и раздел [Releases](https://github.com/Normaldiff1/trickster/releases). Файлы из других мест могут отличаться: сверяйте SHA-256.

---

### Возможности

- **Один файл.** `Trickster.exe` (около 1 МБ) содержит интерфейс, движок, списки, шаблоны и WinDivert. Установка не нужна.
- **Поток.** Живая лента соединений на стартовой странице: с каким хостом работает движок, какой приём выбран, был ли сбой и на что переключились, задержка ответа и скорость, а также кнопка включения движка и общие показатели. Клик по строке (или ↑/↓ и Enter с клавиатуры) открывает карточку приёма в «Приёмах».
- **Трикстер.** Свои приёмы обработки TCP и UDP, автоподбор по SNI, обучение по сетям, свои домены, параметры имитации, подавление RST, метка MD5 и подстройка TTL.
- **Приёмы.** Наглядная лаборатория: из чего состоит ClientHello и что делает выбранный приём — по шагам. Схемы справочные, а список хостов внизу — из выученных приёмов движка.
- **Точка доступа.** Мобильная точка доступа Windows под управлением Trickster: тумблер «Точка доступа» в шапке страницы включает и выключает её (состояние запоминается), рядом — имя сети (SSID), пароль и диапазон Wi-Fi: авто, 2,4 или 5 ГГц (после смены диапазона телефон нужно переподключить). В статусе видно, сколько клиентов подключено, скорость связи с телефоном и текущая скорость через релей.
- **Релей для подключённых устройств.** Для сайтов из списков Trickster принимает DNS-запросы и TCP 443 от подключённых устройств и проводит трафик через движок: TLS остаётся сквозным, сертификат — настоящий, а к каждому узлу применяется подобранный приём. Остальные запросы идут напрямую. QUIC с телефона (UDP 443) отсекается тумблером, чтобы приложения сразу переходили на TCP. На телефоне ничего настраивать не нужно — достаточно подключиться к Wi-Fi; оба тумблера — в карточке «Для точки доступа», в строке релея видны счётчики TCP/DNS/QUIC, ретраи и отклик.
- **Проверка.** TLS-проверка Discord, YouTube и Google, сравнение с движком и без него, фоновый мониторинг с историей.
- **Диагностика.** Определение характера проблемы с доменом, проба IP/SNI, проба провайдера, копирование статуса и снимок отчёта.
- **Списки.** Обновляемые списки целей и исключений; свои правки в `user`-файлах не затираются.
- **Журнал и настройки.** Понятный журнал, автозапуск, сворачивание в трей, горячая клавиша `Ctrl+Alt+Z`, акцентные цвета и «Быстрая настройка».

### Скриншоты

| Поток | Приёмы |
|---|---|
| ![Поток](docs/screenshots/01-home.png) | ![Приёмы](docs/screenshots/02-lab.png) |
| **Списки** | **Проверка** |
| ![Списки](docs/screenshots/03-lists.png) | ![Проверка](docs/screenshots/04-check.png) |
| **Инструкция** | **Движок** |
| ![Инструкция](docs/screenshots/05-help.png) | ![Движок](docs/screenshots/06-engine.png) |
| **Точка доступа** | **Диагностика** |
| ![Точка доступа](docs/screenshots/07-hotspot.png) | ![Диагностика](docs/screenshots/08-diag.png) |
| **Журнал** | **Настройки** |
| ![Журнал](docs/screenshots/09-log.png) | ![Настройки](docs/screenshots/10-settings.png) |
| **О программе** | |
| ![О программе](docs/screenshots/11-about.png) | |

### Использование

1. Скачайте `Trickster.exe` из [последнего релиза](https://github.com/Normaldiff1/trickster/releases/latest) и запустите от имени администратора — без этого Windows не даст программе работать с сетевыми пакетами.
2. На стартовой странице «Поток» нажмите кнопку питания внизу слева (или `Ctrl+Alt+Z`): движок сам подберёт приём для вашей сети и запомнит удачные варианты.
3. Если что-то не открывается, загляните в «Проверку» или «Диагностику» — там видно, на каком этапе проблема.
4. Кнопка закрытия сворачивает программу в трей; полностью выйти можно через значок в трее. `Ctrl+Alt+Z` включает и выключает движок из любого окна.
5. Настройки, списки и журнал лежат в `C:\ProgramData\Trickster\` (`core` — рабочие файлы, `user` — ваши правки). При обновлении они не перезаписываются.

### Сборка

Нужны Windows 10/11 x64, .NET Framework 4.8 (входит в систему) и PowerShell 7.

```powershell
git clone https://github.com/Normaldiff1/trickster.git
cd trickster
pwsh -File build.ps1 -OutDir out
```

На выходе — `out\Trickster.exe`. Компиляция идёт системным `csc.exe`, доустанавливать ничего не нужно: исходники, списки, шаблоны, WinDivert и иконка уже в репозитории.

Поднять версию и собрать описание релиза:

```powershell
pwsh -File bump-version.ps1 -Version X.Y.Z
pwsh -File release-notes.ps1 -ReleaseRoot D:\release -OutDir D:\release\notes
```

### Проверка целостности

В каждом релизе рядом с `Trickster.exe` лежит `SHA256.txt`. Сверить скачанный файл:

```powershell
Get-FileHash .\Trickster.exe -Algorithm SHA256
```

Хеш также указан в описании релиза. Встроенная самопроверка — `Trickster.exe --selftest`: она не запускает движок и не меняет настройки.

### Зависимости

- [WinDivert](https://github.com/basil00/WinDivert) — драйвер и библиотека для работы с сетевыми пакетами (встроены в exe; двойная лицензия LGPL v3 / GPL v2, используется LGPL v3).
- [Flowseal/zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) — списки целей и шаблоны пакетов (MIT; часть данных восходит к [bol-van/zapret](https://github.com/bol-van/zapret)).
- Всё остальное — собственный код Trickster и данные Flowseal (см. выше); других сторонних библиотек и установщиков нет.

Подробности и полные тексты лицензий — в [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) и папке [`third-party`](third-party).

### Лицензия

Собственный код Trickster распространяется по лицензии [MIT](LICENSE). Сторонние компоненты — на своих условиях (см. раздел выше).

### Благодарность

- [basil00](https://github.com/basil00) — за [WinDivert](https://github.com/basil00/WinDivert).
- [Flowseal](https://github.com/Flowseal) и [bol-van](https://github.com/bol-van) — за списки целей и шаблоны пакетов.
- [romanvht](https://github.com/romanvht) — за идею оформления README в [ByeByeDPI](https://github.com/romanvht/ByeByeDPI).

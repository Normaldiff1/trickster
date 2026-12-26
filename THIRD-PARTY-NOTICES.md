# Сторонние компоненты

Trickster распространяется по лицензии MIT (см. [LICENSE](LICENSE)). В поставку
(`Trickster.exe`) встроены следующие сторонние компоненты; они распространяются
на своих условиях, отличных от лицензии Trickster.

## WinDivert

- **Файлы:** `core-data\bin\WinDivert.dll`, `core-data\bin\WinDivert64.sys`
  (вшиты в exe как ресурсы и распаковываются при первом запуске в
  `C:\ProgramData\Trickster\core\`).
- **Автор:** basil00 и участники проекта — https://github.com/basil00/WinDivert
- **Лицензия:** двойная, на выбор — GNU LGPL v3 или GNU GPL v2. В Trickster
  используется вариант **LGPL v3**. Файлы не изменялись.
- **Текст лицензии** (LGPLv3, GPLv3 и GPLv2): [third-party/WinDivert-LICENSE.txt](third-party/WinDivert-LICENSE.txt).
- **Исходный код** WinDivert доступен в upstream-репозитории; библиотека
  поставляется отдельным файлом, поэтому её можно заменить своей сборкой.

## Списки целей и шаблоны пакетов Flowseal / zapret

- **Файлы:** `core-lists\*.txt` (списки доменов и IP-адресов),
  `core-data\bin\*.bin` (шаблоны TLS ClientHello, QUIC Initial, STUN и UDP-пейлоады).
- **Источник:** https://github.com/Flowseal/zapret-discord-youtube (часть файлов
  восходит к https://github.com/bol-van/zapret).
- **Лицензия:** MIT — Copyright (c) 2016-2026 bol-van, Copyright (c) 2024-2026 Flowseal.
  Текст: [third-party/zapret-Flowseal-LICENSE.txt](third-party/zapret-Flowseal-LICENSE.txt).
- Trickster не использует исполняемые файлы zapret/winws: из репозитория Flowseal
  взяты только данные (списки и шаблоны). Списки можно обновлять из окна программы.

## Оформление README

Вёрстка README вдохновлена оформлением проекта
[ByeByeDPI](https://github.com/romanvht/ByeByeDPI). Код, изображения и тексты
оттуда не заимствованы; скриншоты и логотип — собственные.

## Всё остальное

Интерфейс, движок «Трикстер», иконки (включая `app.ico`), сборочные скрипты и
документация — собственный код Trickster под лицензией MIT.

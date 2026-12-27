# Собирает корректные описания релизов из накопленных заметок.
# Для каждой версии: свой раздел «Что нового в X.Y» (только её изменения) + «Ранее» + общие разделы.
param(
    [string]$ReleaseRoot = 'D:\AISpace\release',
    [string]$OutDir = 'D:\AISpace\release\notes-fixed'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-Version([string]$name) {
    if ($name -match '^v?(\d+)\.(\d+)(?:\.(\d+))?$') { $patch = if ($matches[3]) { [int]$matches[3] } else { 0 }; return ([int]$matches[1] * 1000000) + ([int]$matches[2] * 1000) + $patch }
    return 0
}

# версии по возрастанию
$dirs = Get-ChildItem -LiteralPath $ReleaseRoot -Directory |
        Where-Object { $_.Name -match '^v\d+\.\d+(\.\d+)?$' } |
        Sort-Object { Get-Version $_.Name }

$all = @{}
foreach ($d in $dirs) {
    $notesPath = Join-Path $d.FullName 'RELEASE-NOTES.md'
    if (-not (Test-Path $notesPath)) { continue }
    $text = [IO.File]::ReadAllText($notesPath)
    $bullets = [regex]::Matches($text, '(?m)^- .+$') | ForEach-Object { $_.Value.Trim() }
    $all[$d.Name] = [pscustomobject]@{
        Version = $d.Name
        Text = $text
        Bullets = @($bullets)
    }
}

# статические разделы берём из последней версии (Возможности, Установка, Важно, Лицензии).
# Берём последнюю папку, у которой ЕСТЬ заметки: новая версия на момент запуска скрипта
# может быть ещё без RELEASE-NOTES.md, и тогда брать её текст не из чего.
$withNotes = @($dirs | Where-Object { $all.ContainsKey($_.Name) })
if ($withNotes.Count -eq 0) { throw 'Ни в одной папке release нет RELEASE-NOTES.md' }
$latestName = ($withNotes | Select-Object -Last 1).Name
$latestText = $all[$latestName].Text

function Get-Section([string]$text, [string]$title, [string[]]$stopTitles) {
    $pattern = "(?ms)^## " + [regex]::Escape($title) + "\s*\r?\n(.*?)(?=^## |\z)"
    $m = [regex]::Match($text, $pattern)
    if (-not $m.Success) { return $null }
    return $m.Groups[1].Value.Trim()
}

$summaryTemplate = 'Trickster — утилита контроля и диагностики сетевого трафика для Windows. Один `.exe` ({0} МБ): встроенный модуль обработки трафика «Трикстер», списки узлов и драйвер WinDivert. Запуск от имени администратора — и можно работать.'
$quickHint = '> 💡 **Впервые здесь?** В актуальной версии откройте «Настройки» и нажмите **«Быстрая настройка»** — она одним нажатием применит рекомендуемый профиль: TTL 15, все режимы обработки, голос, автопоиск IP (DoH при этом выключается, файлы `doh-hosts.txt` и `doh-servers.txt` не меняются).'
$capSection = @'
- **Поток** — живая лента соединений на стартовой странице: с каким узлом работает модуль, какой приём выбран, был ли сбой и на что переключились, задержка ответа и скорость, кнопка включения модуля и сводные показатели; клик по строке (или ↑/↓ и Enter с клавиатуры) открывает карточку приёма в «Приёмах»
- **Приёмы** — наглядная лаборатория: из чего состоит ClientHello и что делает выбранный приём, по шагам; схемы справочные, хосты внизу — из выученных приёмов движка
- **Модуль обработки «Трикстер»** — собственный модуль обработки пакетов внутри приложения: режим подбирается под конкретный узел и подсеть и запоминается; при сбое автоматически включается резервный профиль
- **22 готовых профиля обработки** — встроенные наборы параметров с переключением на лету
- **Подбор профиля** — перебор с замером времени отклика Discord, YouTube и Google (холодный и тёплый замер), рейтинг и отметки «проверено»
- **Свои профили** — собственный набор параметров обработки, генераторы вариантов (повторы, перекрытие, метка MD5, TTL), удаление проигравших
- **Списки узлов** — правка `list-general.txt`, `*-user.txt` и `ipset-all.txt` в программе, обновление из репозитория, правки переживают обновления
- **Игровой фильтр** — режимы «Выключен / TCP+UDP / только TCP / только UDP», проверка диапазонов, автодетект запущенной игры
- **Профили настроек** — «профиль обработки + повторы + игровой фильтр + списки» под именем, привязка к сети (Wi-Fi или шлюз)
- **Монитор доступности** — фоновая проверка Discord/YouTube/Google, история задержек, автопереключение при обрыве
- **Диагностика соединений** — DNS, TCP и TLS: сбросы, молчаливые обрывы, проверка DNS-ответов на согласованность; сравнение с обработкой трафика и без неё
- **Живые наблюдения** — карточка на странице «Диагностика»: сколько сбросов и молчаливых обрывов видит программа прямо сейчас
- **Активная проба адресов** — по кнопке: контрольный адрес `1.1.1.1` и до трёх адресов цели, отдельные таймауты DNS/TCP/TLS и понятный вердикт
- **Свои узлы в «Трикстере»** — добавить домен в цели модуля из интерфейса (запись в `list-general-user.txt`, перезапуск только для новых целей) и сразу проверить его пробой
- **Слой DNS** — DoH (Cloudflare → Google), правка `hosts` с резервной копией и проверкой живости адресов, `doh-pins.txt` для CDN
- **Точка доступа** — мобильная точка доступа Windows: включение и выключение тумблером, имя сети, пароль и диапазон Wi-Fi (авто, 2,4 или 5 ГГц), число клиентов, скорость связи с телефоном и текущая скорость через релей
- **Релей для подключённых устройств** — DNS-запросы и TCP 443 к сайтам из списков идут через движок Trickster (TLS сквозной, приём подбирается для каждого узла), остальное — напрямую; счётчики TCP/DNS/QUIC, ретраи и отклик; QUIC с телефона отсекается тумблером
- **Обновление и самообновление** — проверка SHA-256 скачанного exe, откат при ошибке
- **Отчёт для разбора проблем** — один файл с настройками, диагностикой, замерами, рейтингом и журналом
- **Горячая клавиша** `Ctrl+Alt+Z`, автозапуск, трей, акцентные цвета
'@
$install    = Get-Section $latestText 'Установка' $null
$important  = Get-Section $latestText 'Важно' $null
$licenses   = Get-Section $latestText 'Сторонние компоненты и лицензии' $null

if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

$names = $dirs.Name
foreach ($name in $names) {
    if (-not $all.ContainsKey($name)) { continue }   # папка без RELEASE-NOTES.md — пропускаем
    $cur = $all[$name]
    $idx = [array]::IndexOf($names, $name)
    $prevBullets = @()
    if ($idx -gt 0 -and $all.ContainsKey($names[$idx - 1])) { $prevBullets = $all[$names[$idx - 1]].Bullets }

    # только новые пункты этой версии
    $added = @($cur.Bullets | Where-Object { $prevBullets -notcontains $_ })

    # накопленное «ранее» — всё, что было до этой версии
    $older = @()
    for ($i = 0; $i -lt $idx; $i++) { if ($all.ContainsKey($names[$i])) { $older += $all[$names[$i]].Bullets } }
    $older = @($older | Select-Object -Unique)

    $sb = [Text.StringBuilder]::new()
    foreach ($m in [regex]::Matches($cur.Text, '(?m)^> .+$')) { [void]$sb.AppendLine($m.Value); [void]$sb.AppendLine() }
    [void]$sb.AppendLine("# Trickster $name")
    [void]$sb.AppendLine()
    $exePath = Join-Path (Join-Path $ReleaseRoot $name) 'Trickster.exe'
    $sizeMb = if (Test-Path $exePath) { [math]::Round((Get-Item $exePath).Length / 1MB, 2) } else { 0 }
    [void]$sb.AppendLine([string]::Format($summaryTemplate, $sizeMb))
    [void]$sb.AppendLine()
    if ($quickHint) { [void]$sb.AppendLine($quickHint); [void]$sb.AppendLine() }
    [void]$sb.AppendLine("## Что нового в $($name.TrimStart('v'))")
    [void]$sb.AppendLine()
    if ($added.Count -eq 0) { [void]$sb.AppendLine('- изменений нет') }
    foreach ($b in $added) { [void]$sb.AppendLine($b) }
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('_Изменения предыдущих версий — в описаниях соответствующих релизов._')
    [void]$sb.AppendLine()
    if ($capSection) { [void]$sb.AppendLine('## Возможности'); [void]$sb.AppendLine(); [void]$sb.AppendLine($capSection); [void]$sb.AppendLine() }
    if ($install)    { [void]$sb.AppendLine('## Установка');  [void]$sb.AppendLine(); [void]$sb.AppendLine($install);    [void]$sb.AppendLine() }

    # SHA — из файла версии
    $shaFile = Join-Path (Join-Path $ReleaseRoot $name) 'SHA256.txt'
    $sha = if (Test-Path $shaFile) { ((Get-Content $shaFile -Raw) -split '\s+')[0] } else { '—' }
    [void]$sb.AppendLine('## SHA256')
    [void]$sb.AppendLine()
    [void]$sb.AppendLine('```')
    [void]$sb.AppendLine("$sha  Trickster.exe")
    [void]$sb.AppendLine('```')
    [void]$sb.AppendLine()

    if ($important) { [void]$sb.AppendLine('## Важно'); [void]$sb.AppendLine(); [void]$sb.AppendLine($important); [void]$sb.AppendLine() }
    if ($licenses)  { [void]$sb.AppendLine('## Сторонние компоненты и лицензии'); [void]$sb.AppendLine(); [void]$sb.AppendLine($licenses) }

    $target = Join-Path $OutDir "$name-RELEASE-NOTES.md"
    [IO.File]::WriteAllText($target, $sb.ToString(), [Text.UTF8Encoding]::new($false))
    Write-Output ("{0}: новых пунктов {1}, всего раньше {2} -> {3}" -f $name, $added.Count, $older.Count, $target)
}

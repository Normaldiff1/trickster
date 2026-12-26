#requires -Version 7.0
<#
  publish-source.ps1 — бэкап исходников Trickster на GitHub (Normaldiff1/trickster).

  Кладёт в репозиторий снимок исходников и файлов сборки текущей версии,
  коммитит его, ставит тег vX.Y.Z и пушит main и тег.

  Токен не сохраняется и не попадает в аргументы процессов: передаётся git
  через переменные окружения GIT_CONFIG_* только на время push.
  Пример: $env:GH_TOKEN = 'github_pat_...'; pwsh -File publish-source.ps1 -Version X.Y.Z
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Token = $env:GH_TOKEN,
    [string]$RepoDir = (Join-Path $PSScriptRoot 'github-src'),
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($Version -notmatch '^\d+\.\d+(\.\d+)?$') { throw "Формат версии: X.Y или X.Y.Z, получено '$Version'" }
$tag = "v$Version"
$remote = 'https://github.com/Normaldiff1/trickster.git'

# 1. рабочая копия репозитория
if (-not (Test-Path -LiteralPath (Join-Path $RepoDir '.git'))) {
    if (Test-Path -LiteralPath $RepoDir) {
        # чужой/непустой каталог не трогаем: опечатка в -RepoDir не должна ничего удалять
        $existing = @(Get-ChildItem -LiteralPath $RepoDir -Force)
        if ($existing.Count -gt 0) { throw "Каталог $RepoDir не пуст и не является git-репозиторием — укажи другой -RepoDir" }
    }
    git clone --quiet $remote $RepoDir
    if ($LASTEXITCODE -ne 0) { throw "git clone завершился с кодом $LASTEXITCODE" }
    git -C $RepoDir branch -M main
}
else {
    git -C $RepoDir fetch --quiet origin 2>$null
    if ($LASTEXITCODE -ne 0) { throw "git fetch завершился с кодом $LASTEXITCODE" }
    git -C $RepoDir show-ref --verify --quiet refs/remotes/origin/main
    if ($LASTEXITCODE -eq 0) { git -C $RepoDir reset --quiet --hard origin/main }
}

# 2. снимок: чистим рабочую копию (кроме .git) и копируем актуальные файлы
git -C $RepoDir config core.autocrlf false
Get-ChildItem -LiteralPath $RepoDir -Force | Where-Object { $_.Name -ne '.git' } | Remove-Item -Recurse -Force
$srcRoot = Join-Path $PSScriptRoot 'src'
Get-ChildItem -LiteralPath $srcRoot -Recurse -File -Filter '*.cs' | Where-Object { $_.Length -gt 0 } | ForEach-Object {
    $dst = Join-Path (Join-Path $RepoDir 'src') $_.FullName.Substring($srcRoot.Length + 1)
    New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
    Copy-Item -LiteralPath $_.FullName -Destination $dst -Force
}
$items = @('core-lists', 'core-data', 'app.ico', 'app.manifest', 'make-icon.py', 'make-icon.ps1', 'icon-preview.png', 'build.ps1', 'bump-version.ps1', 'release-notes.ps1', 'publish-source.ps1', 'README.md', 'README.en.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'docs', 'third-party', 'CODE-MAP.md', 'RELEASE-POLICY.md')
foreach ($it in $items) {
    $from = Join-Path $PSScriptRoot $it
    if (-not (Test-Path -LiteralPath $from)) { throw "Нет файла или каталога для снимка: $it" }
    Copy-Item -LiteralPath $from -Destination (Join-Path $RepoDir $it) -Recurse -Force
}
$ignore = @('# артефакты сборки и локальные ключи', 'staging*/', 'preview/', 'release/', '*.exe', '*.pdb', '*.pfx', '*.token', 'key.pem')
Set-Content -LiteralPath (Join-Path $RepoDir '.gitignore') -Value $ignore -Encoding utf8NoBOM

# 3. коммит и тег
git -C $RepoDir add -A
$changes = @(git -C $RepoDir status --porcelain)
if ($changes.Count -gt 0) {
    git -C $RepoDir -c user.name='Normaldiff1' -c user.email='Normaldiff1@users.noreply.github.com' commit --quiet -m "Trickster $Version"
    if ($LASTEXITCODE -ne 0) { throw "git commit завершился с кодом $LASTEXITCODE" }
}
$head = (git -C $RepoDir rev-parse HEAD)
$tagAt = ''
$hasTag = @(git -C $RepoDir tag --list $tag)
if ($hasTag.Count -gt 0) { $tagAt = (git -C $RepoDir rev-parse "$tag^{commit}") }
if ($tagAt -ne $head) { git -C $RepoDir tag -f $tag }
Write-Host ("Снимок {0}: изменений {1}, тег {2}, коммит {3}" -f $Version, $changes.Count, $tag, $head.Substring(0, 7))

if ($DryRun) { Write-Host 'DryRun: push не выполнялся'; exit 0 }

# 4. push: main и тег одной командой; уже опубликованный тег не переписываем
if ([string]::IsNullOrWhiteSpace($Token)) { throw 'Нужен токен GitHub: -Token или $env:GH_TOKEN' }
$remoteTag = @(git -C $RepoDir ls-remote --tags origin "refs/tags/$tag")
if ($remoteTag.Count -gt 0 -and -not (($remoteTag[0] -split "`t")[0]).StartsWith($head)) { throw "Тег $tag уже опубликован на другом коммите — подними версию" }
$basic = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes('x-access-token:' + $Token))
$env:GIT_TERMINAL_PROMPT = '0'
$env:GIT_CONFIG_COUNT = '1'
$env:GIT_CONFIG_KEY_0 = 'http.extraHeader'
$env:GIT_CONFIG_VALUE_0 = "Authorization: Basic $basic"
try {
    git -C $RepoDir push --quiet --atomic origin main "refs/tags/$tag"
    if ($LASTEXITCODE -ne 0) { throw "git push завершился с кодом $LASTEXITCODE" }
}
finally {
    Remove-Item Env:GIT_CONFIG_COUNT, Env:GIT_CONFIG_KEY_0, Env:GIT_CONFIG_VALUE_0 -ErrorAction SilentlyContinue
}
Write-Host ("Опубликовано: main и тег {0} → {1}" -f $tag, $remote)

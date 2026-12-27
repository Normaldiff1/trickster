#requires -Version 7.0
<#
  build.ps1 — собирает Trickster.exe (движок «Трикстер», без zapret).

  Что делает:
    1. Пакует собственные списки целей core-lists\ в targets.zip (только домены/ipset,
       никаких bin\ и .bat от zapret).
    2. Компилирует исходники системным csc.exe (.NET Framework 4.8) с вшитым ресурсом Targets.

  Результат: <OutDir>\Trickster.exe — один файл, ничего рядом не нужно.

  Примечание: параметр -PackDir оставлен для совместимости со старыми вызовами,
  но больше не используется: zapret в сборке нет.
#>
[CmdletBinding()]
param(
    [string]$PackDir = 'D:\Zapret\zapret-discord-youtube-1.10.4',
    [string]$OutDir  = $PSScriptRoot,
    [string]$ListsDir = (Join-Path $PSScriptRoot 'core-lists')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$srcDir = Join-Path $PSScriptRoot 'src'
$sources = @()
if (Test-Path -LiteralPath $srcDir -PathType Container) {
    $sources = @(Get-ChildItem -LiteralPath $srcDir -Recurse -Filter *.cs -File |
        Where-Object { $_.FullName -notmatch '\\(bin|obj|\.git)\\' } |
        Sort-Object FullName | Select-Object -ExpandProperty FullName)
    if ($sources.Count -eq 0) { throw "В каталоге нет .cs файлов: $srcDir" }
}
else {
    $src = Join-Path $PSScriptRoot 'Trickster.cs'
    if (-not (Test-Path -LiteralPath $src)) { throw "Исходник не найден: $src" }
    $sources = @($src)
}

$manifest = Join-Path $PSScriptRoot 'app.manifest'
$icon = Join-Path $PSScriptRoot 'app.ico'
$exe = Join-Path $OutDir 'Trickster.exe'

if (-not (Test-Path -LiteralPath $ListsDir)) { throw "Списки целей не найдены: $ListsDir" }
if (-not (Test-Path -LiteralPath $icon)) { throw "Иконка не найдена: $icon (запусти make-icon.ps1 или make-icon.py)" }
if (-not (Test-Path -LiteralPath $OutDir -PathType Container)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

$work = Join-Path $env:TEMP ('zo-build-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $work -Force | Out-Null
Write-Host "Временный каталог: $work" -ForegroundColor DarkGray

# ---------------------------------------------------------------- 1. цели

$stage = Join-Path $work 'stage'
New-Item -ItemType Directory -Path (Join-Path $stage 'lists') -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stage 'bin') -Force | Out-Null
Copy-Item -Path (Join-Path $ListsDir '*') -Destination (Join-Path $stage 'lists') -Recurse -Force
$dataBin = Join-Path $PSScriptRoot 'core-data\bin'
if (Test-Path -LiteralPath $dataBin) { Copy-Item -Path (Join-Path $dataBin '*') -Destination (Join-Path $stage 'bin') -Recurse -Force }
Get-ChildItem -LiteralPath (Join-Path $stage 'lists') -Filter '*.backup' -ErrorAction SilentlyContinue | Remove-Item -Force

$packVersion = '2.29-core'
Set-Content -LiteralPath (Join-Path $stage 'pack.version') -Value $packVersion -Encoding ascii -NoNewline

$targetsPath = Join-Path $work 'targets.zip'
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $targetsPath -CompressionLevel Optimal
$targetsMb = [math]::Round((Get-Item -LiteralPath $targetsPath).Length / 1MB, 2)
Write-Host ("Списки целей: {0} МБ, файлов: {1}" -f $targetsMb, (Get-ChildItem -LiteralPath (Join-Path $stage 'lists') -File).Count) -ForegroundColor Green

# ---------------------------------------------------------------- 2. компиляция

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe не найден: $csc" }
# UIA-провайдер ползунка (RangeValuePattern) — сборки WPF из той же .NET Framework.
$wpf = Join-Path $fw 'WPF'
foreach ($uiaDll in @('UIAutomationProvider.dll', 'UIAutomationTypes.dll', 'WindowsBase.dll'))
{
    if (-not (Test-Path -LiteralPath (Join-Path $wpf $uiaDll))) { throw "Не найдена сборка UIA: $uiaDll" }
}

$cscArgs = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/optimize+'
    '/codepage:65001'
    "/out:$exe"
    "/win32manifest:$manifest"
    "/win32icon:$icon"
    "/resource:$targetsPath,Targets"
    '/r:System.dll'
    '/r:System.Core.dll'
    '/r:System.Drawing.dll'
    '/r:System.Windows.Forms.dll'
    '/r:System.IO.Compression.dll'
    '/r:System.Web.Extensions.dll'
    '/r:System.Xml.Linq.dll'
    "/r:$(Join-Path $wpf 'UIAutomationProvider.dll')"
    "/r:$(Join-Path $wpf 'UIAutomationTypes.dll')"
    "/r:$(Join-Path $wpf 'WindowsBase.dll')"
)
$cscArgs += $sources

Write-Host ("Исходников: {0} файл(ов)" -f $sources.Count) -ForegroundColor DarkGray
Write-Host 'Компиляция...' -ForegroundColor DarkGray
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "csc завершился с кодом $LASTEXITCODE" }

$sizeMb = [math]::Round((Get-Item -LiteralPath $exe).Length / 1MB, 2)
Write-Host ("Готово: {0}  ({1} МБ)" -f $exe, $sizeMb) -ForegroundColor Green
if (Get-Command Update-AppVersion -ErrorAction SilentlyContinue) { } # no-op

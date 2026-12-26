# Меняет версию приложения в исходнике.
#   X.Y     — новая функциональность
#   X.Y.Z   — мелкая правка или багфикс (Z — номер фикса)
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [switch]$DryRun,
    [string]$Source = (Join-Path $PSScriptRoot 'src\Program.cs')
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+(\.\d+)?$') { throw "Формат версии: X.Y или X.Y.Z, получено '$Version'" }
if (-not (Test-Path -LiteralPath $Source)) { throw "Исходник не найден: $Source" }

$text = [IO.File]::ReadAllText($Source)
$pattern = 'public const string AppVersion = "\d+\.\d+(\.\d+)?";'
if ($text -notmatch $pattern) { throw 'Константа AppVersion не найдена' }

$old = [regex]::Match($text, $pattern).Value
$new = 'public const string AppVersion = "' + $Version + '";'
if ($DryRun) { Write-Output "было:  $old"; Write-Output "станет: $new"; return }

[IO.File]::WriteAllText($Source, $text.Replace($old, $new), (New-Object Text.UTF8Encoding $false))
Write-Output "AppVersion = $Version"

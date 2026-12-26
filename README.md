# Trickster

Утилита контроля и диагностики сетевого трафика для Windows: один `.exe`, свой движок «Трикстер», списки целей и драйвер WinDivert.

## Сборка

Нужны Windows 10/11 x64, .NET Framework 4.8 (системный `csc.exe`) и PowerShell 7.

```powershell
pwsh -File build.ps1 -OutDir out
```

На выходе — `out\Trickster.exe`. Исходники лежат в `src\**\*.cs`, списки целей — в `core-lists\`, драйвер WinDivert и шаблоны — в `core-data\bin\`, иконка — `app.ico`, манифест — `app.manifest`. Сборка не требует ничего, кроме этого репозитория.

## Релизы

Готовые сборки, заметки к версиям и SHA-256: https://github.com/Normaldiff1/trickster/releases

В репозитории — снимок исходников каждой версии: тег `vX.Y.Z` соответствует релизу `X.Y.Z`.

## Структура

| Путь | Что это |
|---|---|
| `src\` | исходники (C# 5, .NET Framework 4.8) |
| `core-lists\` | списки целей, вшиваются в exe ресурсом `Targets` |
| `core-data\bin\` | WinDivert.dll, WinDivert64.sys и шаблоны TLS/QUIC — тоже вшиваются в `Targets` |
| `build.ps1` | сборка `Trickster.exe` |
| `bump-version.ps1` | поднять версию в `src\Program.cs` |
| `release-notes.ps1` | собрать описание релиза из `RELEASE-NOTES.md` |
| `publish-source.ps1` | снимок исходников в GitHub + тег `vX.Y.Z` |
| `CODE-MAP.md` | карта модулей |
| `RELEASE-POLICY.md` | порядок выпуска версий |

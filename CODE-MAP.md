# Карта кода Trickster

Источник: `src` — файлов 64 (на 2026-12-27). Сгенерировано 2026-12-10 22:04 (`tools/make-code-map.ps1`); файлы, добавленные позже, в карте не отражены — полный список смотри в `src`.

Нужна, чтобы сразу открывать нужное место, а не искать его grep-ом. После переноса кода на модули — перегенерировать.

Изменения 26–27.12.2026: добавлены `src\Ui\Flow.cs` (`FlowFmt`, `FlowLane`, `FlowStatus`, `FlowBoard`, `FlowTile`, `FlowPowerButton`, `FlowView`), `src\Ui\Lab.cs` (`TrickStep`, `TrickShow`, `LabStats`, `LabCard`, `LabView`), `src\Forms\MainForm.Pages.Lab.cs` (страница «Приёмы», ключ `lab`) и иконка `lab` в `Theme.DrawIcon`; переписаны `src\Forms\MainForm.Pages.Dashboard.cs` и `src\Ui\Theme.cs`; удалены `src\Ui\DashboardControls.cs`, `NavItem`, `GroupLabel`. Остальные размеры и строки в карте — на 2026-12-10.

## src\Data\GameDb.cs (90 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–37 | 13 | class | `GameDef` |
| 39–89 | 51 | class | `GameDb` |

| строка | блок |
|---|---|
| 23 | детект игр |

## src\Data\Strategy.cs (34 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 23–33 | 11 | class | `Strategy` |

## src\Forms\MainForm.cs (1744 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–1743 | 1722 | class | `MainForm` |

| строка | блок |
|---|---|
| 214 | подсказки |
| 279 | каркас |
| 420 | страница 4 |
| 501 | акцентный цвет |
| 600 | рисование |
| 642 | перетаскивание |
| 681 | страт |
| 742 | старт |
| 922 | списки |
| 995 | горячая клавиша |
| 1231 | dpi-тест |
| 1319 | автозапуск |
| 1387 | настройки |
| 1623 | журнал |
| 1671 | трей/выход |

## src\Forms\MainForm.Dns.cs (394 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–393 | 372 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | DNS через DoH |

## src\Forms\MainForm.Health.cs (1834 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 23–1833 | 1811 | class | `MainForm` |
| 1073–1088 | 16 | class | `↳ MainForm.DiagResult` |

| строка | блок |
|---|---|
| 25 | мониторинг здоровья |
| 801 | профили |
| 1056 | диагностика |

## src\Forms\MainForm.Pages.Build.cs (1264 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–1263 | 1242 | class | `MainForm` |
| 30–57 | 28 | class | `↳ MainForm.BenchResult` |

| строка | блок |
|---|---|
| 24 | страница 5 |
| 26 | страница «Подбор» |
| 28 | страница «Подбор» |
| 510 | страница «Свои» |

## src\Forms\MainForm.Pages.Dashboard.cs (357 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 12–356 | 345 | class | `MainForm` |

## src\Forms\MainForm.Pages.Engine.cs (1678 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–1677 | 1656 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | страница «Трикстер» |
| 239 | «Свои домены» (цели движка) |
| 681 | движок «Трикстер» |

## src\Forms\MainForm.Pages.Help.cs (85 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–84 | 75 | class | `MainForm` |

## src\Forms\MainForm.Pages.Lists.cs (538 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–537 | 516 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | страница «Списки» |
| 218 | страница 2 |
| 220 | страница «Игровой фильтр» |
| 277 | детект игры |

## src\Forms\MainForm.Pages.Strategies.cs (138 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 7–137 | 131 | class | `MainForm` |

## src\Forms\MainForm.Pins.cs (187 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 12–186 | 175 | class | `MainForm` |

| строка | блок |
|---|---|
| 14 | закрепление адресов |

## src\Forms\MainForm.Report.cs (132 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–131 | 110 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | страница 3 |
| 26 | отчёт и история |

## src\Forms\MainForm.Updates.cs (519 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–390 | 369 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | обновление программы |
| 494 | обновления |

## src\Net\Doh.cs (132 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 24–131 | 108 | class | `Doh` |

## src\Net\DomainList.cs (232 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 14–231 | 218 | class | `DomainList` |

## src\Net\IpSniProbe.cs (332 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 29–41 | 13 | class | `ProbeHop` |
| 43–54 | 12 | class | `ProbeResult` |
| 56–331 | 276 | class | `IpSniProbe` |

| строка | блок |
|---|---|
| 12 | активная проба «IP или SNI» |

## src\Net\NetPorts.cs (126 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 24–125 | 102 | class | `NetPorts` |

## src\Net\Updater.cs (269 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–266 | 242 | class | `Updater` |
| 83–92 | 10 | class | `↳ Updater.AppRelease` |
| 156–162 | 7 | class | `↳ Updater.ReleaseInfo` |

| строка | блок |
|---|---|
| 23 | сеть |

## src\Program.cs (180 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 24–179 | 156 | class | `Program` |

| строка | блок |
|---|---|
| 22 | запуск |

## src\Trickster\Acceptance.cs (449 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 23–445 | 423 | class | `EngineAcceptance` |
| 276–287 | 12 | class | `↳ EngineAcceptance.State` |

## src\Trickster\Blobs.cs (65 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 9–64 | 56 | class | `Blobs` |

## src\Trickster\CustomStrategy.cs (352 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 19–81 | 63 | class | `CustomStrategy` |
| 88–351 | 264 | class | `CustomStrategies` |

## src\Trickster\Engine.Core.cs (1188 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–1188 | 1164 | class | `TricksterEngine` |
| 28–51 | 24 | class | `↳ TricksterEngine.TestSeg` |

## src\Trickster\Engine.Flows.cs (521 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–521 | 497 | class | `TricksterEngine` |
| 28–51 | 24 | class | `↳ TricksterEngine.Flow` |

## src\Trickster\Engine.Fwd.cs (857 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 14–857 | 844 | partial class | `TricksterEngine` (точка доступа: FORWARD-перехват, NAT-пары, подмена адреса) |
| 50–75 | 26 | class | `↳ TricksterEngine.FwdFlow` |

## src\Trickster\Engine.L7.cs (823 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–823 | 799 | class | `TricksterEngine` |

## src\Trickster\Engine.Net.cs (382 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–382 | 358 | class | `TricksterEngine` |

## src\Trickster\Engine.Patterns.cs (914 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–914 | 890 | class | `TricksterEngine` |

## src\Trickster\Engine.Resp.cs (365 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–365 | 341 | class | `TricksterEngine` |

## src\Trickster\Engine.Rst.cs (612 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–612 | 588 | class | `TricksterEngine` |

## src\Trickster\Engine.Selftest.cs (2732 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–2732 | 2708 | class | `TricksterEngine` |

## src\Trickster\Engine.Send.cs (674 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–674 | 650 | class | `TricksterEngine` |

## src\Trickster\Engine.Targets.cs (559 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–559 | 535 | class | `TricksterEngine` |

## src\Trickster\Engine.Tricks.cs (1339 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–1339 | 1315 | class | `TricksterEngine` |

## src\Trickster\Engine.Udp.cs (800 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–800 | 776 | class | `TricksterEngine` |
| 28–42 | 15 | class | `↳ TricksterEngine.UdpSession` |
| 44–58 | 15 | class | `↳ TricksterEngine.GameSession` |

## src\Trickster\Engine.Voice.cs (597 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–597 | 573 | class | `TricksterEngine` |
| 28–37 | 10 | struct | `↳ TricksterEngine.VoiceFlowKey` |

## src\Trickster\ShadowLearn.cs (308 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 19–307 | 289 | class | `ShadowLearn` |

## src\Ui\Controls.cs (635 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 12–48 | 37 | class | `LogicalPanel` |
| 50–104 | 55 | class | `NavItem` |
| 106–120 | 15 | class | `GroupLabel` |
| 122–173 | 52 | class | `ToggleSwitch` |
| 175–244 | 70 | class | `SliderBar` |
| 246–299 | 54 | class | `AccentButton` |
| 301–358 | 58 | class | `StrategyChip` |
| 360–392 | 33 | class | `InfoRow` |
| 394–414 | 21 | class | `WinButton` |
| 416–451 | 36 | class | `Swatch` |
| 453–495 | 43 | class | `DarkInput` |
| 497–523 | 27 | class | `TabButton` |
| 525–581 | 57 | class | `SlimScroll` |
| 583–634 | 52 | class | `Ui` |

## src\Ui\DashboardControls.cs (удалён 27.12.2026; было 330 строк — историческая справка)

`HealthSample` теперь в `src\Ui\Flow.cs`; `DashboardEvent`, `MetricCard`, `LatencyChart`, `EventFeed` удалены.

| строки | размер | тип | имя |
|---|---|---|---|
| 11–19 | 9 | class | `HealthSample` |
| 21–27 | 7 | class | `DashboardEvent` |
| 29–119 | 91 | class | `MetricCard` |
| 121–279 | 159 | class | `LatencyChart` |
| 281–329 | 49 | class | `EventFeed` |

## src\Ui\Hints.cs (138 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 26–82 | 57 | class | `HintForm` |
| 85–137 | 53 | class | `Hints` |

| строка | блок |
|---|---|
| 23 | форма |

## src\Ui\Theme.cs (224 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–223 | 214 | class | `Theme` |

## src\Ui\UpdateDialog.cs (184 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 24–183 | 160 | class | `UpdateDialog` |

## Что где искать

- движок «Трикстер»: `TricksterEngine` (сегментация, приёмы hfs/fake/multisplit/ALT6, склейка ClientHello, `--selftest`, самоадаптация);
- точка доступа (hotspot-forward): `src\Trickster\Engine.Fwd.cs` (слой FORWARD, NAT-пары из SYN-ACK, подмена адреса на NAT-пару), тумблер `_tgHotspot` в `MainForm.cs`, ключ реестра `HotspotForward` (Start-only);
- DNS/DoH: класс `Doh` + блок «DNS через DoH» в `MainForm` (запись `hosts`, `doh-pins.txt`);
- автоподбор/калибровка/страховка: `AutoTuneTricks`, `CalibrateEngine`, `EngineWatchTick`;
- стратегии и запуск winws: `BatParser`, `Strategy`, блоки «старт», «страт», «обновление программы»;
- UI: `Theme`, контролы (`ToggleSwitch`, `SliderBar`, `AccentButton`, `SlimScroll`…), страницы «страница N».

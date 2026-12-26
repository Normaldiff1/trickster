# Карта кода Trickster

Источник: `src` — файлов 64. Сгенерировано 2026-12-27 04:39 локальным скриптом `tools\make-code-map.ps1` (в публичный снимок не входит; запускать из папки проекта).

Нужна, чтобы сразу открывать нужное место, а не искать его grep-ом. После переноса кода на модули — перегенерировать.

Изменения 26–27.12.2026: добавлены `src\Ui\Flow.cs` (`FlowFmt`, `FlowLane`, `FlowStatus`, `FlowBoard`, `FlowTile`, `FlowPowerButton`, `FlowView`), `src\Ui\Lab.cs` (`TrickStep`, `TrickShow`, `LabStats`, `LabCard`, `LabView`), `src\Forms\MainForm.Pages.Lab.cs` (страница «Приёмы», ключ `lab`) и иконка `lab` в `Theme.DrawIcon`; переписаны `src\Forms\MainForm.Pages.Dashboard.cs` и `src\Ui\Theme.cs`; удалены `src\Ui\DashboardControls.cs`, `NavItem`, `GroupLabel`.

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

## src\Forms\MainForm.cs (1259 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–1259 | 1238 | class | `MainForm` |

| строка | блок |
|---|---|
| 274 | подсказки |
| 346 | каркас |
| 474 | страница 4 |
| 580 | акцентный цвет |
| 680 | рисование |
| 722 | перетаскивание |
| 773 | страт |
| 834 | старт |
| 1025 | списки |
| 1098 | горячая клавиша |

## src\Forms\MainForm.DiagCustom.cs (268 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 11–267 | 257 | class | `MainForm` |

## src\Forms\MainForm.Dns.cs (548 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–547 | 526 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | DNS через DoH |
| 359 | автопоиск рабочих IP |

## src\Forms\MainForm.EngineActivity.cs (178 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–177 | 168 | class | `MainForm` |

## src\Forms\MainForm.Health.cs (1750 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 23–1749 | 1727 | class | `MainForm` |
| 995–1010 | 16 | class | `↳ MainForm.DiagResult` |

| строка | блок |
|---|---|
| 25 | мониторинг здоровья |
| 714 | профили |
| 977 | диагностика |

## src\Forms\MainForm.Hotkeys.cs (36 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 5–35 | 31 | class | `MainForm` |

## src\Forms\MainForm.LayoutAudit.cs (88 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–87 | 78 | class | `MainForm` |

## src\Forms\MainForm.Legacy.cs (1585 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 28–1584 | 1557 | class | `MainForm` |
| 30–34 | 5 | struct | `↳ MainForm.POINT` |
| 37–44 | 8 | struct | `↳ MainForm.MINMAXINFO` |
| 1494–1500 | 7 | struct | `↳ MainForm.RECT` |
| 1503–1509 | 7 | struct | `↳ MainForm.NCCALCSIZE_PARAMS` |

## src\Forms\MainForm.ListsUpdate.cs (298 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 12–297 | 286 | class | `MainForm` |

| строка | блок |
|---|---|
| 14 | автообновление списков Flowseal и DNS-списков |

## src\Forms\MainForm.Pages.Build.cs (1259 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–1258 | 1237 | class | `MainForm` |
| 30–57 | 28 | class | `↳ MainForm.BenchResult` |

| строка | блок |
|---|---|
| 24 | страница 5 |
| 26 | страница «Подбор» |
| 28 | страница «Подбор» |
| 505 | страница «Свои» |

## src\Forms\MainForm.Pages.Dashboard.cs (90 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 9–89 | 81 | class | `MainForm` |

## src\Forms\MainForm.Pages.Engine.cs (1835 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–1834 | 1813 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | страница «Трикстер» |
| 278 | «Свои домены» (цели движка) |
| 738 | движок «Трикстер» |

## src\Forms\MainForm.Pages.Help.cs (118 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–117 | 108 | class | `MainForm` |

## src\Forms\MainForm.Pages.Hotspot.cs (605 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–387 | 378 | class | `MainForm` |

| строка | блок |
|---|---|
| 12 | страница «Точка доступа» |

## src\Forms\MainForm.Pages.Lab.cs (18 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 6–17 | 12 | class | `MainForm` |

## src\Forms\MainForm.Pages.Lists.cs (492 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–491 | 470 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | страница «Списки» |
| 178 | страница 2 |
| 180 | страница «Игровой фильтр» |
| 238 | детект игры |

## src\Forms\MainForm.Pages.Strategies.cs (138 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 7–137 | 131 | class | `MainForm` |

## src\Forms\MainForm.Pins.cs (194 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 12–193 | 182 | class | `MainForm` |

| строка | блок |
|---|---|
| 14 | закрепление адресов |

## src\Forms\MainForm.ProviderProbe.cs (165 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 15–164 | 150 | class | `MainForm` |

## src\Forms\MainForm.Report.cs (163 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–162 | 141 | class | `MainForm` |

| строка | блок |
|---|---|
| 27 | страница 3 |
| 29 | отчёт и история |

## src\Forms\MainForm.Resize.cs (44 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 12–43 | 32 | class | `MainForm` |

## src\Forms\MainForm.Snapshot.cs (121 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–120 | 111 | class | `MainForm` |

## src\Forms\MainForm.Tray.cs (28 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 6–27 | 22 | class | `MainForm` |

## src\Forms\MainForm.Updates.cs (533 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 22–403 | 382 | class | `MainForm` |

| строка | блок |
|---|---|
| 24 | обновление программы |
| 508 | обновления |

## src\Net\Doh.cs (181 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 26–180 | 155 | class | `Doh` |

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

## src\Net\ListsAuto.cs (266 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 15–265 | 251 | class | `ListsAuto` |

## src\Net\NetPorts.cs (126 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 24–125 | 102 | class | `NetPorts` |

## src\Net\ProviderProbe.cs (311 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 17–30 | 14 | class | `ProviderHostResult` |
| 32–39 | 8 | class | `ProviderReport` |
| 41–310 | 270 | class | `ProviderProbe` |

| строка | блок |
|---|---|
| 11 | проба провайдера |

## src\Net\Updater.cs (269 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–267 | 243 | class | `Updater` |
| 84–93 | 10 | class | `↳ Updater.AppRelease` |
| 157–163 | 7 | class | `↳ Updater.ReleaseInfo` |

| строка | блок |
|---|---|
| 23 | сеть |

## src\Program.cs (312 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 26–311 | 286 | class | `Program` |
| 274–295 | 22 | struct | `↳ Program.RECT` |

| строка | блок |
|---|---|
| 24 | запуск |

## src\Trickster\Blobs.cs (79 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 9–78 | 70 | class | `Blobs` |

## src\Trickster\CustomStrategy.cs (352 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 19–81 | 63 | class | `CustomStrategy` |
| 88–351 | 264 | class | `CustomStrategies` |

## src\Trickster\Engine.Core.cs (1208 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–1208 | 1184 | class | `TricksterEngine` |
| 28–51 | 24 | class | `↳ TricksterEngine.TestSeg` |

## src\Trickster\Engine.Cutoff.cs (162 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 13–161 | 149 | class | `TricksterEngine` |

## src\Trickster\Engine.Flows.cs (553 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–553 | 529 | class | `TricksterEngine` |
| 28–51 | 24 | class | `↳ TricksterEngine.Flow` |

## src\Trickster\Engine.Fwd.cs (1351 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 14–1350 | 1337 | class | `TricksterEngine` |
| 65–88 | 24 | class | `↳ TricksterEngine.FwdFlow` |

| строка | блок |
|---|---|
| 1259 | хуки для selftest (сеть и WinDivert не нужны) |

## src\Trickster\Engine.Hotspot.cs (275 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 15–274 | 260 | class | `TricksterEngine` |

## src\Trickster\Engine.Jitter.cs (129 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 9–128 | 120 | class | `TricksterEngine` |

## src\Trickster\Engine.L7.cs (884 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–884 | 860 | class | `TricksterEngine` |

## src\Trickster\Engine.Net.cs (382 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–382 | 358 | class | `TricksterEngine` |

## src\Trickster\Engine.Patterns.cs (1249 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–1249 | 1225 | class | `TricksterEngine` |

## src\Trickster\Engine.Relay.cs (1946 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–1945 | 1921 | class | `TricksterEngine` |
| 101–106 | 6 | class | `↳ TricksterEngine.RelayCacheEntry` |
| 109–128 | 20 | class | `↳ TricksterEngine.RelayConn` |

## src\Trickster\Engine.Resp.cs (406 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–406 | 382 | class | `TricksterEngine` |

## src\Trickster\Engine.Rst.cs (633 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–633 | 609 | class | `TricksterEngine` |

## src\Trickster\Engine.Selftest.cs (3696 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–3696 | 3672 | class | `TricksterEngine` |

## src\Trickster\Engine.Send.cs (716 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–716 | 692 | class | `TricksterEngine` |

## src\Trickster\Engine.Targets.cs (558 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–558 | 534 | class | `TricksterEngine` |

## src\Trickster\Engine.Tricks.cs (1382 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–1382 | 1358 | class | `TricksterEngine` |

## src\Trickster\Engine.Udp.cs (807 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–807 | 783 | class | `TricksterEngine` |
| 28–42 | 15 | class | `↳ TricksterEngine.UdpSession` |
| 44–58 | 15 | class | `↳ TricksterEngine.GameSession` |

## src\Trickster\Engine.Udp.Frag.cs (217 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 14–216 | 203 | class | `TricksterEngine` |

## src\Trickster\Engine.Voice.cs (599 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 25–599 | 575 | class | `TricksterEngine` |
| 28–37 | 10 | struct | `↳ TricksterEngine.VoiceFlowKey` |

## src\Trickster\Engine.Wave.cs (211 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 8–210 | 203 | class | `TricksterEngine` |

## src\Trickster\FallbackJournal.cs (80 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 13–79 | 67 | class | `EngineFallback` |

## src\Trickster\ShadowLearn.cs (308 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 19–307 | 289 | class | `ShadowLearn` |

## src\Ui\Controls.cs (653 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 12–48 | 37 | class | `LogicalPanel` |
| 50–101 | 52 | class | `ToggleSwitch` |
| 103–174 | 72 | class | `SliderBar` |
| 176–235 | 60 | class | `AccentButton` |
| 237–294 | 58 | class | `StrategyChip` |
| 296–328 | 33 | class | `InfoRow` |
| 330–350 | 21 | class | `WinButton` |
| 352–387 | 36 | class | `Swatch` |
| 389–464 | 76 | class | `DarkInput` |
| 466–497 | 32 | class | `TabButton` |
| 499–593 | 95 | class | `SlimScroll` |
| 595–651 | 57 | class | `Ui` |

## src\Ui\Flow.cs (1241 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 11–22 | 12 | class | `HealthSample` |
| 25–42 | 18 | class | `FlowFmt` |
| 45–70 | 26 | class | `FlowLane` |
| 73–512 | 440 | class | `FlowBoard` |
| 514–522 | 9 | class | `FlowStatus` |
| 525–601 | 77 | class | `FlowTile` |
| 604–703 | 100 | class | `FlowPowerButton` |
| 706–1240 | 535 | class | `FlowView` |

## src\Ui\Hints.cs (143 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 26–84 | 59 | class | `HintForm` |
| 87–142 | 56 | class | `Hints` |

| строка | блок |
|---|---|
| 23 | форма |

## src\Ui\Lab.cs (861 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 11–27 | 17 | class | `TrickStep` |
| 30–196 | 167 | class | `TrickShow` |
| 199–242 | 44 | class | `LabStats` |
| 245–330 | 86 | class | `LabCard` |
| 333–860 | 528 | class | `LabView` |

## src\Ui\Theme.cs (296 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 10–295 | 286 | class | `Theme` |

## src\Ui\UpdateDialog.cs (184 строк)

| строки | размер | тип | имя |
|---|---|---|---|
| 24–183 | 160 | class | `UpdateDialog` |

## Что где искать

- движок «Трикстер»: `TricksterEngine` (сегментация, приёмы hfs/fake/multisplit/ALT6, склейка ClientHello, `--selftest`, самоадаптация);
- поток и приёмы: `src\Ui\Flow.cs` (страница «Поток»: полосы хостов, док, журнал событий), `src\Ui\Lab.cs` (страница «Приёмы»: карточки `TrickShow`, сцена `PaintStage`, `LabStats.Collect`);
- точка доступа (hotspot-forward): `src\Trickster\Engine.Fwd.cs` (слой FORWARD, NAT-пары из SYN-ACK, подмена адреса на NAT-пару), релей `src\Trickster\Engine.Relay.cs` (DNS + TCP 443, `HandleRelayClient`, `RelayPump`), тумблер `_tgHotspotPower` в `MainForm.Pages.Hotspot.cs`, ключи реестра `HotspotForward`, `HotspotCutQuic`, `HotspotUserOff`;
- DNS/DoH: класс `Doh` + блок «DNS через DoH» в `MainForm` (запись `hosts`, `doh-pins.txt`);
- автоподбор/калибровка/страховка: `AutoTuneTricks`, `CalibrateEngine`, `EngineWatchTick`;
- стратегии и запуск winws: `BatParser`, `Strategy`, блоки «старт», «страт», «обновление программы»;
- UI: `Theme`, контролы (`ToggleSwitch`, `SliderBar`, `AccentButton`, `SlimScroll`…), страницы «страница N».

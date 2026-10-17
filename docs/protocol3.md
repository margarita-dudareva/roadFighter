# Протокол RoadFighter v3 — изменения относительно v2

`ProtocolConstants.Version = 3`. Клиент v2 получит `Error(UnsupportedVersion)`.

## Трассы

`Track` (1 байт): `1` Пригород, `2` Лес, `3` Мост, `4` Пляж, `5` Горная дорога, `6` Сельская местность.
Значения совпадают с папками в `assets/categories/road`. Любое другое значение — `Error(InvalidRoomSettings)`.

## Изменённые сообщения (поля дописаны в конец)

| Сообщение | Что добавлено |
|-----------|---------------|
| `CreateRoom` (0x0062) | `byte track` — трасса комнаты |
| `QuickMatch` (0x0067) | `byte track` — гонка пройдёт на трассе того, кто стоял в очереди первым |
| `RoomInfo` (в `RoomList`, `RoomState`) | `byte track` |
| `RaceResultEntry` (в `RaceResults`) | `int32 raceTimeMs` — время заезда, 0 у не доехавших |

Время заезда **измеряет сервер**: от сигнала `RaceStarted` до получения `FinishRace`. Клиент его не присылает.

## Рекорды трасс

| Код | Тип | Направление | Поля |
|-----|-----|-------------|------|
| `0x0045` | `GetTrackRecords` | C → S | `string token` |
| `0x0046` | `TrackRecords` | S → C | список `TrackRecordEntry`: `byte track`, `int64 userId`, `string login`, `int32 raceTimeMs`, `int64 achievedAtUnixMs` |

В ответе по одной записи на трассу — самый быстрый заезд. Трассы без заездов в списке отсутствуют.
При равном времени рекорд у того, кто показал его раньше.

## База данных

В `scores` добавлены `track SMALLINT` и `race_time_ms INTEGER` (для старых баз — через `ALTER TABLE … IF NOT EXISTS`).
Старые записи получают `0` и в рекорды трасс не попадают.

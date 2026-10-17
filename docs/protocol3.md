# Протокол RoadFighter v3 — изменения относительно v2

> Это краткий список изменений. Полная и актуальная спецификация (в том числе `GetOnlinePlayers`/`OnlinePlayers` и `FindPlayer`/`PlayerFound`,
> которых здесь нет) — [protocol-v3.md](protocol-v3.md).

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

## Заявки в друзья

`AddFriend` (0x0050) больше не создаёт дружбу сразу, а отправляет **заявку**; друзьями игроки становятся, когда получатель согласится.

| Код | Тип | Направление | Поля |
|-----|-----|-------------|------|
| `0x0050` | `AddFriend` | C → S | `string token`, `string login`. Ответ: `Ack(AddFriend)`; получателю, если он онлайн, уходит `FriendRequest` |
| `0x0056` | `GetFriendRequests` | C → S | `string token` |
| `0x0057` | `FriendRequestList` | S → C | список `FriendRequestInfo`: `int64 fromUserId`, `string fromLogin` — входящие заявки |
| `0x0058` | `FriendRequest` | S → C | `FriendRequestInfo` — новая заявка (push) |
| `0x0059` | `RespondFriendRequest` | C → S | `string token`, `int64 fromUserId`, `bool accept` |

- Согласие: оба получают `FriendUpdate` (отправитель — если онлайн), обоим выдаётся достижение «первый друг».
- Отказ: заявка удаляется, в ответ `Ack(RespondFriendRequest)`; отправитель ничего не получает. Новую заявку отправить можно.
- Если получатель уже сам отправил заявку отправителю, дружба создаётся сразу (`FriendUpdate` обоим).
- Заявки хранятся в БД (таблица `friend_requests`): офлайн-игрок увидит их после входа через `GetFriendRequests`.
- Новые коды ошибок: `FriendRequestAlreadySent` (25), `FriendRequestNotFound` (26).

## Удаление игрока из команды

| Код | Тип | Направление | Поля |
|-----|-----|-------------|------|
| `0x006B` | `KickFromRoom` | C → S | `string token`, `int64 userId` |

Только хозяин комнаты и только пока гонка не началась (`Waiting`). Удалённый получает `RoomLeft` (причина «хозяин удалил вас из команды»),
остальные — `RoomState`, хозяин — `Ack(KickFromRoom)`. В приватную комнату удалённый вернётся только по новому приглашению.
Ошибки: `NotInRoom`, `NotRoomHost`, `InvalidRoomState` (себя удалить нельзя; гонка уже идёт).

# Все сообщения протокола RoadFighter (v13)

Сводная таблица всех типов пакетов актуальной версии. Подробности с примерами и диаграммами — в описаниях
версий: база [protocol-v3.md](protocol-v3.md), изменения [v4–v5](protocol4.md), [v6–v7](protocol7.md),
[v8](protocol8.md), [v9–v11](protocol11.md), [v12](protocol12.md), [v13](protocol13.md).
Источник истины — код: [`PacketType.cs`](../server/Shared/Protocol/PacketType.cs), сообщения в
[`server/Shared/Messages/`](../server/Shared/Messages).

## Кадр и типы данных

```
TCP:  [length: uint32 BE][type: uint16 BE][payload: length байт]   length — длина только payload, ≤ 64 КБ
UDP:  [type: uint16 BE][payload]                                    одна датаграмма = одно сообщение
```

| Тип в таблице | Как кодируется |
|---------------|----------------|
| `byte`, `bool` | 1 байт (`bool`: 0 или 1) |
| `uint16`, `int32`, `int64`, `float` | big-endian, 2 / 4 / 8 / 4 байта (`float` — IEEE 754) |
| `string` | `uint16` длина в байтах + UTF-8 |
| `list<T>` | `uint16` число элементов + элементы подряд |
| `T?` | `bool` есть/нет + `T`, если есть |
| `Track` | `byte`: 1 Пригород, 2 Лес, 3 Мост, 4 Пляж, 5 Горная дорога, 6 Сельская местность |

**Каналы.** Всё идёт по TCP. После входа клиент может привязать UDP (`UdpHello`), и тогда `PlayerInput` и
`RaceSnapshot` ходят по UDP на том же порту, а если UDP не проходит — по-прежнему по TCP.

**Обозначения.** C → S — клиент серверу, S → C — сервер клиенту. 🔒 — первое поле `string token`;
без верного токена сервер отвечает `Error(NotAuthenticated)` или `Error(InvalidToken)`.
«Ответ» — что сервер шлёт в ответ на запрос (кроме `Error`, который возможен на любой запрос).

## 0x000x — соединение

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0001` | `Hello` | C → S | `uint16 protocolVersion` | Первый пакет после подключения. Ответ: `Welcome` или `Error(UnsupportedVersion)` |
| `0x0002` | `Welcome` | S → C | `int32 sessionId`, `int32 heartbeatIntervalMs` | Рукопожатие прошло |
| `0x0003` | `Disconnect` | оба | `string reason` | Вежливое закрытие соединения |
| `0x0004` | `Error` | S → C | `uint16 code`, `string message` | Ошибка запроса; коды — ниже |
| `0x0005` | `Ack` | S → C | `uint16 requestType`, `string message` | Успех запроса без отдельного ответа (выход, заявка в друзья, выход из комнаты и т. п.) |

## 0x001x — heartbeat

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0010` | `Ping` | оба | `int64 timestamp` | Ответ: `Pong` с тем же `timestamp`. Без пакетов дольше таймаута соединение закрывается |
| `0x0011` | `Pong` | оба | `int64 timestamp` | — |

## 0x002x — отладка и общий чат

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0020` | `Echo` | оба | `string text` | Сервер возвращает тот же текст (для тест-клиента) |
| `0x0021` | `Chat` 🔒 | C → S | `token`, `string text` | Общий чат лобби (те же ограничения, что у `RoomChat`). Рассылка `ChatBroadcast` всем вошедшим. Ошибки: `InvalidChatMessage`, `ChatSpam`. С 1.0.4 игровой клиент его не показывает (только тест-клиент) |
| `0x0022` | `ChatBroadcast` | S → C | `int64 senderId`, `string senderLogin`, `string text` | Сообщение общего чата |

## 0x003x — регистрация и вход

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0030` | `Register` | C → S | `string login`, `string password` | Ответ: `AuthSuccess`. Ошибки: `InvalidLogin`, `LoginTaken`, `WeakPassword` |
| `0x0031` | `Login` | C → S | `string login`, `string password` | Ответ: `AuthSuccess`. Ошибки: `InvalidCredentials`, `TooManyAttempts` |
| `0x0032` | `AuthSuccess` | S → C | `string token`, `int64 userId`, `string login`, `int64 expiresAtUnixMs` | Токен сессии |
| `0x0033` | `Logout` 🔒 | C → S | `token` | Ответ: `Ack` |

## 0x004x — профиль, рекорды, игроки, скины

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0040` | `GetProfile` 🔒 | C → S | `token` | Ответ: `Profile` |
| `0x0041` | `Profile` | S → C | `int64 userId`, `string login`, `int32 coins`, `int32 bestScore`, `int32 racesPlayed`, `int32 wins`, `list<InventoryItem>`, `list<Achievement>`, `list<Track> finishedTracks` | Также приходит сам после заезда и покупок |
| `0x0042` | `GetTopScores` 🔒 | C → S | `token`, `int32 count` | Ответ: `TopScores` |
| `0x0043` | `TopScores` | S → C | `list<ScoreEntry>` | Общий рейтинг по очкам |
| `0x0044` | `AchievementUnlocked` | S → C | `Achievement` | Получено достижение |
| `0x0045` | `GetTrackRecords` 🔒 | C → S | `token` | Ответ: `TrackRecords` |
| `0x0046` | `TrackRecords` | S → C | `list<TrackRecordEntry>` | Лучшее время на каждой трассе |
| `0x0047` | `GetOnlinePlayers` 🔒 | C → S | `token` | Ответ: `OnlinePlayers` |
| `0x0048` | `OnlinePlayers` | S → C | `list<OnlinePlayerInfo>` | Кто сейчас в сети |
| `0x0049` | `FindPlayer` 🔒 | C → S | `token`, `string query` | Ответ: `PlayerFound` или `Error(UserNotFound)` |
| `0x004A` | `PlayerFound` | S → C | `int64 userId`, `string login`, `bool isFriend`, `bool isOnline` | — |
| `0x004B` | `GetTrackTop` 🔒 | C → S | `token`, `Track track`, `int32 count` | Ответ: `TrackTop` |
| `0x004C` | `TrackTop` | S → C | `Track track`, `list<TrackTopEntry>` | Топ-10 по времени на трассе |
| `0x004D` | `SelectSkin` 🔒 | C → S | `token`, `byte skinNumber` | Купить (1000 монет) или выбрать скин 1–15. Ответ: `SkinSelectionResult` |
| `0x004E` | `SkinSelectionResult` | S → C | `byte skinNumber`, `bool success`, `string message` | — |

## 0x005x — друзья

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0050` | `AddFriend` 🔒 | C → S | `token`, `string login` | Заявка в друзья. Ответ: `Ack`; второму игроку — `FriendRequest`. Ошибки: `UserNotFound`, `AlreadyFriends`, `CannotAddSelf`, `FriendRequestAlreadySent` |
| `0x0051` | `RemoveFriend` 🔒 | C → S | `token`, `string login` | Ответ: `FriendRemoved` обоим. Ошибка: `NotFriends` |
| `0x0052` | `GetFriends` 🔒 | C → S | `token` | Ответ: `FriendList` |
| `0x0053` | `FriendList` | S → C | `list<FriendInfo>` | — |
| `0x0054` | `FriendUpdate` | S → C | `FriendInfo` | Друг вошёл, вышел, сменил комнату или принял заявку |
| `0x0055` | `FriendRemoved` | S → C | `int64 userId`, `string login` | — |
| `0x0056` | `GetFriendRequests` 🔒 | C → S | `token` | Ответ: `FriendRequestList` |
| `0x0057` | `FriendRequestList` | S → C | `list<FriendRequestInfo>` | Входящие заявки |
| `0x0058` | `FriendRequest` | S → C | `FriendRequestInfo` | Новая входящая заявка |
| `0x0059` | `RespondFriendRequest` 🔒 | C → S | `token`, `int64 fromUserId`, `bool accept` | Ответ: при согласии `FriendUpdate` (друг появляется в списке у обоих), при отказе `Ack`. Ошибка: `FriendRequestNotFound` |

## 0x006x — лобби и комнаты

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0060` | `ListRooms` 🔒 | C → S | `token` | Ответ: `RoomList` |
| `0x0061` | `RoomList` | S → C | `list<RoomInfo>` | Открытые комнаты |
| `0x0062` | `CreateRoom` 🔒 | C → S | `token`, `string name`, `byte maxPlayers`, `bool isPrivate`, `Track track` | Ответ: `RoomState`. Ошибки: `AlreadyInRoom`, `InvalidRoomSettings`, `TrackLocked` |
| `0x0063` | `JoinRoom` 🔒 | C → S | `token`, `int32 roomId` | Ответ: `RoomState` всем в комнате. Ошибки: `RoomNotFound`, `RoomFull`, `RoomAccessDenied`, `InvalidRoomState` |
| `0x0064` | `LeaveRoom` 🔒 | C → S | `token` | Ответ: `RoomLeft`; остальным — `RoomState` |
| `0x0065` | `RoomState` | S → C | `RoomInfo`, `list<RoomPlayerInfo>` | Состав и настройки комнаты после любого изменения |
| `0x0066` | `RoomLeft` | S → C | `int32 roomId`, `string reason` | Игрок вышел или его исключили |
| `0x0067` | `QuickMatch` 🔒 | C → S | `token`, `Track track` | Быстрый поиск соперника. Ответ: `Ack`, затем `RoomState` найденной комнаты; через 10 с без пары — заезд с ботом. Ошибки: `AlreadySearching`, `TrackLocked` |
| `0x0068` | `CancelQuickMatch` 🔒 | C → S | `token` | Ответ: `Ack` |
| `0x0069` | `InviteToRoom` 🔒 | C → S | `token`, `string friendLogin` | Другу приходит `RoomInvite`. Ошибки: `NotFriends`, `FriendOffline`, `NotInRoom` |
| `0x006A` | `RoomInvite` | S → C | `int32 roomId`, `string roomName`, `int64 fromUserId`, `string fromLogin` | Приглашение в комнату |
| `0x006B` | `KickFromRoom` 🔒 | C → S | `token`, `int64 userId` | Только хозяин. Ответ: `Ack`; исключённому — `RoomLeft`. Ошибка: `NotRoomHost` |
| `0x006C` | `RoomChat` 🔒 | C → S | `token`, `string text` | Чат команды (до 200 символов, не больше 5 сообщений за 10 с, тот же текст — не чаще раза в 30 с). Ошибки: `NotInRoom`, `InvalidChatMessage`, `ChatSpam` |
| `0x006D` | `RoomChatBroadcast` | S → C | `int32 roomId`, `int64 senderId`, `string senderLogin`, `string text` | Сообщение чата команды |
| `0x006E` | `SetRoomTrack` 🔒 | C → S | `token`, `Track track` | Только хозяин. Ответ: `RoomState`. Ошибки: `NotRoomHost`, `TrackLocked` |

## 0x007x — заезд и наблюдение

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0070` | `StartGame` 🔒 | C → S | `token` | Только хозяин. Ответ: `GameCountdown` всем. Ошибки: `NotRoomHost`, `NotEnoughPlayers`, `InvalidRoomState` |
| `0x0071` | `GameCountdown` | S → C | `int32 roomId`, `int32 seconds` | Отсчёт до старта |
| `0x0072` | `RaceStarted` | S → C | `int32 roomId`, `int32 timeLimitSeconds`, `int32 seed`, `Track track`, `int32 trackPieces`, `int32 tickRate`, `list<RaceParticipantInfo>` | Старт. Из `seed` обе стороны строят одинаковый мир |
| `0x0073` | — | — | — | С v6 не используется (финиш определяет сервер) |
| `0x0074` | `RaceResults` | S → C | `int32 roomId`, `list<RaceResultEntry>` | Итоги: места, очки, время, монеты, болид |
| `0x0075` | `GetLiveRaces` 🔒 | C → S | `token` | Ответ: `LiveRaces` |
| `0x0076` | `LiveRaces` | S → C | `list<LiveRaceInfo>` | Идущие заезды, которые можно смотреть |
| `0x0077` | `WatchRace` 🔒 | C → S | `token`, `int32 roomId` | Ответ: `RaceWatchStatus`, затем `RaceStarted`, `RaceSnapshot`, `RaceResults` этой комнаты |
| `0x0078` | `StopWatchingRace` 🔒 | C → S | `token`, `int32 roomId` | Перестать смотреть |
| `0x0079` | `RaceWatchStatus` | S → C | `int32 roomId`, `bool accepted`, `string message` | Отказ — для приватной команды или закончившегося заезда |

## 0x008x — магазин улучшений

| Код | Сообщение | Направление | Поля | Ответ / когда |
|-----|-----------|-------------|------|---------------|
| `0x0080` | `BuyUpgrade` 🔒 | C → S | `token`, `byte kind` (1 скорость, 2 разгон, 3 управляемость) | Ответ: `Profile` с новыми монетами и уровнями, затем `UpgradeResult` |
| `0x0081` | `UpgradeResult` | S → C | `byte kind`, `bool success`, `byte level`, `string message` | Уровень 0–3; отказ при нехватке монет или максимальном уровне |

## 0x01xx — игровой процесс

| Код | Сообщение | Канал | Направление | Поля | Ответ / когда |
|-----|-----------|-------|-------------|------|---------------|
| `0x0100`, `0x0101` | — | — | — | — | С v6 не используются |
| `0x0102` | `PlayerInput` 🔒 | UDP или TCP | C → S | `token`, `int32 firstSeq`, `list<byte> inputs` (≤ 16) | Каждый тик (30 Гц). Байт ввода: бит 0 газ, 1 тормоз, 2 влево, 3 вправо, 4 первая передача. Повторяет последние вводы на случай потерь |
| `0x0103` | `RaceSnapshot` | UDP или TCP | S → C | `int32 roomId`, `int32 tick`, `list<RacerSnapshotEntry>`, `WolfChaseState?` | Каждый тик: состояние всех машин (и волка в погоне) |
| `0x0104` | `UdpHello` | UDP | C → S | `string token`, `bool confirmed` | Привязать UDP-адрес к сессии. Ответ: `UdpWelcome` |
| `0x0105` | `UdpWelcome` | UDP | S → C | — | UDP работает |

## Вложенные структуры

| Структура | Поля |
|-----------|------|
| `InventoryItem` | `byte type` (1 монеты, 2 улучшение, 3 скин, 4 болид), `string code`, `int32 quantity`, `bool equipped` |
| `Achievement` | `string code`, `int64 unlockedAtUnixMs` |
| `ScoreEntry` | `int32 rank`, `int64 userId`, `string login`, `int32 score`, `int64 achievedAtUnixMs` |
| `TrackRecordEntry` | `Track track`, `int64 userId`, `string login`, `int32 raceTimeMs`, `int64 achievedAtUnixMs` |
| `TrackTopEntry` | `int32 rank`, `int64 userId`, `string login`, `int32 raceTimeMs`, `int64 achievedAtUnixMs` |
| `OnlinePlayerInfo` | `int64 userId`, `string login`, `bool isFriend` |
| `FriendInfo` | `int64 userId`, `string login`, `bool isOnline`, `int32 roomId` (0 — не в комнате) |
| `FriendRequestInfo` | `int64 fromUserId`, `string fromLogin` |
| `RoomInfo` | `int32 roomId`, `string name`, `byte status` (0 ожидание, 1 отсчёт, 2 заезд), `byte playerCount`, `byte maxPlayers`, `bool isPrivate`, `int64 hostUserId`, `Track track` |
| `RoomPlayerInfo` | `int64 userId`, `string login`, `bool isHost` |
| `RaceParticipantInfo` | `int64 userId`, `string login`, `bool isBot`, `float maxSpeed`, `float acceleration`, `float steerSpeed`, `byte skinNumber` |
| `RaceResultEntry` | `int64 userId`, `string login`, `int32 place`, `int32 score`, `bool finished`, `int32 coinsEarned`, `int32 raceTimeMs`, `uint16 coinsCollected` (довезённые, с v13), `uint16 coinsTotal`, `bool bolideCaught` |
| `LiveRaceInfo` | `int32 roomId`, `Track track`, `list<string> logins` |
| `RacerSnapshotEntry` | `int64 userId`, `int32 lastInputSeq`, `RacerState` (побайтно — ниже) |
| `WolfChaseState` | `float x`, `float distance`, `float frontDistance`, `int32 hits`, `bool caught` |

### `RacerState` побайтно

Полное состояние одной машины в снапшоте. Порядок полей на проводе:

```
float   distance, speed, carX, velX, raceTime,
        spinTime, skidTime, blinkTime, slowdownRemaining
byte    skidDir                 // со знаком: -1 влево, 0 нет, 1 вправо
int32   lastMudId
uint16  hits, skids
bool    finished
byte    n, затем n раз: float obstacleX, bool obstacleHit
uint16  coinCount, затем ceil(coinCount / 8) байт: бит i байта k = монета k*8+i взята
byte    bolidePhase             // 0 ждёт, 1 едет, 2 уехал, 3 пойман
float   bolideY
```

## Коды ошибок (`Error.code`)

| Код | Имя | Код | Имя |
|-----|-----|-----|-----|
| 0 | `Unknown` | 24 | `CannotAddSelf` |
| 1 | `ProtocolViolation` | 25 | `FriendRequestAlreadySent` |
| 2 | `UnsupportedVersion` | 26 | `FriendRequestNotFound` |
| 3 | `NotAuthenticated` | 30 | `RoomNotFound` |
| 4 | `AlreadyAuthenticated` | 31 | `RoomFull` |
| 5 | `InvalidLogin` | 32 | `AlreadyInRoom` |
| 6 | `ServerFull` | 33 | `NotInRoom` |
| 7 | `UnexpectedPacket` | 34 | `NotRoomHost` |
| 8 | `HandshakeRequired` | 35 | `InvalidRoomState` |
| 10 | `InvalidToken` | 36 | `NotEnoughPlayers` |
| 11 | `InvalidCredentials` | 37 | `RoomAccessDenied` |
| 12 | `LoginTaken` | 38 | `AlreadySearching` |
| 13 | `WeakPassword` | 39 | `InvalidRoomSettings` |
| 14 | `TooManyAttempts` | 40 | `InvalidChatMessage` |
| 20 | `UserNotFound` | 41 | `ChatSpam` |
| 21 | `AlreadyFriends` | 50 | `TrackLocked` |
| 22 | `NotFriends` | | |
| 23 | `FriendOffline` | | |

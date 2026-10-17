# Протокол RoadFighter v2 — изменения относительно v1

> ⚠️ **Устарело.** Здесь описана версия 2: например, `AddFriend` в ней создаёт дружбу сразу, а в `CreateRoom`, `RoomInfo` и итогах гонки нет
> трассы и времени заезда. Актуальная полная спецификация — [protocol-v3.md](protocol-v3.md).

Базовая спецификация (кадр, типы данных, heartbeat) — в [protocol.md](protocol.md).
Здесь только то, что изменилось или добавилось в версии 2 (`ProtocolConstants.Version = 2`).

Формат кадра не менялся: `[length: uint32 BE][type: uint16 BE][payload]`.

## Несовместимые изменения

| Что | v1 | v2 |
|-----|----|----|
| `Hello` (0x0001) | `uint16 version`, `string playerName` | `uint16 version` — имя теперь берётся из аккаунта |
| `Chat` (0x0021) | `string text` | `string token`, `string text` — нужен вход |
| `ChatBroadcast` (0x0022) | `int32 senderId`, `string senderName`, `string text` | `int64 senderId` (id пользователя), `string senderLogin`, `string text` |
| `ErrorCode` 5 | `InvalidPlayerName` | `InvalidLogin` |
| До `Hello` | ошибка `NotAuthenticated` (3) | ошибка `HandshakeRequired` (8) |

Клиент v1 при подключении получит `Error(UnsupportedVersion)` и будет отключён.

## Новый тип данных: список

```
[uint16 count][элемент 1][элемент 2]...
```

Если `count` больше, чем осталось байт в payload, — нарушение протокола (защита от выделения
огромного массива по мусорному пакету).

## Авторизация и токен

1. `Hello` → `Welcome` (как раньше).
2. `Register` или `Login` → `AuthSuccess` с токеном.
3. Все запросы, помеченные ниже 🔒, первым полем содержат `string token`.
   Сервер проверяет токен **на каждом** таком запросе:
   - соединение не выполнило вход → `Error(NotAuthenticated)`;
   - токен чужой, выдуманный, отозванный или истёкший → `Error(InvalidToken)`.
4. Без входа доступны только `Hello`, `Ping`, `Pong`, `Echo`, `Disconnect`, `Register`, `Login`.

Токен — 32 случайных байта в base64url, живёт `Security:TokenLifetime` (12 ч), хранится в памяти
сервера (после перезапуска сервера нужно войти заново). Один пользователь — одно соединение:
вход с другого соединения закрывает старое (`Disconnect`).
После 5 неудачных `Login` подряд соединение закрывается с `Error(TooManyAttempts)`.

## Новые сообщения

Направление: C→S — клиент серверу, S→C — сервер клиенту (в том числе push без запроса).

### Общие

| Код | Сообщение | Напр. | Поля |
|-----|-----------|-------|------|
| `0x0005` | `Ack` | S→C | `uint16 requestType`, `string message` — подтверждение запроса без отдельного ответа |

### Регистрация и вход (0x003x)

| Код | Сообщение | Напр. | Поля | Ответ |
|-----|-----------|-------|------|-------|
| `0x0030` | `Register` | C→S | `string login`, `string password` | `AuthSuccess` или `Error` |
| `0x0031` | `Login` | C→S | `string login`, `string password` | `AuthSuccess` или `Error` |
| `0x0032` | `AuthSuccess` | S→C | `string token`, `int64 userId`, `string login`, `int64 expiresAtUnixMs` | — |
| `0x0033` | `Logout` 🔒 | C→S | `string token` | `Ack` |

Логин: 3–32 символа (буквы, цифры, `_`, `.`, `-`), без учёта регистра. Пароль: 6–128 символов.
`Register` сразу выполняет вход. На неверный логин и неверный пароль ответ одинаковый —
`Error(InvalidCredentials)`, чтобы нельзя было перебором узнать существующие логины.

### Профиль, рекорды, достижения (0x004x)

| Код | Сообщение | Напр. | Поля |
|-----|-----------|-------|------|
| `0x0040` | `GetProfile` 🔒 | C→S | `string token` |
| `0x0041` | `Profile` | S→C | `int64 userId`, `string login`, `int32 coins`, `int32 bestScore`, `int32 racesPlayed`, `int32 wins`, `list<InventoryItem> inventory`, `list<Achievement> achievements` |
| `0x0042` | `GetTopScores` 🔒 | C→S | `string token`, `int32 count` (1–100) |
| `0x0043` | `TopScores` | S→C | `list<ScoreEntry>` — лучший результат каждого игрока |
| `0x0044` | `AchievementUnlocked` | S→C | `Achievement` (push) |

### Друзья (0x005x)

| Код | Сообщение | Напр. | Поля | Ответ |
|-----|-----------|-------|------|-------|
| `0x0050` | `AddFriend` 🔒 | C→S | `string token`, `string login` | `FriendUpdate` |
| `0x0051` | `RemoveFriend` 🔒 | C→S | `string token`, `string login` | `FriendRemoved` |
| `0x0052` | `GetFriends` 🔒 | C→S | `string token` | `FriendList` |
| `0x0053` | `FriendList` | S→C | `list<FriendInfo>` | — |
| `0x0054` | `FriendUpdate` | S→C | `FriendInfo` | — |
| `0x0055` | `FriendRemoved` | S→C | `int64 userId`, `string login` | — |

Дружба взаимная и добавляется сразу (без подтверждения). Push-уведомления:
- `FriendUpdate` второй стороне, когда её добавили в друзья;
- `FriendUpdate` всем онлайн-друзьям, когда пользователь вошёл или отключился (онлайн-статус);
- `FriendRemoved` второй стороне при удалении.

### Лобби (0x006x)

| Код | Сообщение | Напр. | Поля | Ответ |
|-----|-----------|-------|------|-------|
| `0x0060` | `ListRooms` 🔒 | C→S | `string token` | `RoomList` |
| `0x0061` | `RoomList` | S→C | `list<RoomInfo>` — только открытые комнаты | — |
| `0x0062` | `CreateRoom` 🔒 | C→S | `string token`, `string name`, `uint8 maxPlayers` (2–4), `bool isPrivate` | `RoomState` |
| `0x0063` | `JoinRoom` 🔒 | C→S | `string token`, `int32 roomId` | `RoomState` (всем в комнате) |
| `0x0064` | `LeaveRoom` 🔒 | C→S | `string token` | `RoomLeft` |
| `0x0065` | `RoomState` | S→C | `RoomInfo room`, `list<RoomPlayer> players` | — |
| `0x0066` | `RoomLeft` | S→C | `int32 roomId`, `string reason` | — |
| `0x0067` | `QuickMatch` 🔒 | C→S | `string token` | `Ack` (поиск) или `RoomState` (соперник найден) |
| `0x0068` | `CancelQuickMatch` 🔒 | C→S | `string token` | `Ack` |
| `0x0069` | `InviteToRoom` 🔒 | C→S | `string token`, `string friendLogin` | `Ack` |
| `0x006A` | `RoomInvite` | S→C | `int32 roomId`, `string roomName`, `int64 fromUserId`, `string fromLogin` (push другу) | — |

- `RoomState` рассылается **всем игрокам комнаты** при любом изменении (вход, выход, смена хоста, смена статуса).
- В приватную комнату можно войти только по приглашению; приглашать можно только друзей, которые онлайн.
  Принять приглашение — отправить `JoinRoom` с `roomId` из `RoomInvite`.
- Быстрый поиск: первый игрок ждёт в очереди, второй сводится со **случайным** игроком из очереди;
  создаётся приватная комната на двоих, и отсчёт стартует автоматически.
- Если хост выходит, хостом становится следующий игрок. Пустая комната удаляется.

### Игра в комнате (0x007x)

| Код | Сообщение | Напр. | Поля |
|-----|-----------|-------|------|
| `0x0070` | `StartGame` 🔒 | C→S | `string token` — только хост, минимум 2 игрока |
| `0x0071` | `GameCountdown` | S→C | `int32 roomId`, `int32 seconds` |
| `0x0072` | `RaceStarted` | S→C | `int32 roomId`, `int32 timeLimitSeconds` |
| `0x0073` | `FinishRace` 🔒 | C→S | `string token`, `int32 score` → `Ack` |
| `0x0074` | `RaceResults` | S→C | `int32 roomId`, `list<RaceResultEntry>` |

Статусы комнаты: `Waiting (0) → Countdown (1) → Racing (2) → Waiting`.
Гонка заканчивается, когда финишировали все или истёк лимит времени (не доехавшие — `finished = false`).
Места — по убыванию счёта. Сервер сохраняет результаты в БД, начисляет монеты
(`score / 10`, победителю ещё +50), затем рассылает `RaceResults`, после них — `AchievementUnlocked`.

Каждая комната работает в своём игровом цикле (тик 50 мс), поэтому несколько гонок идут параллельно.

## Структуры

| Структура | Поля |
|-----------|------|
| `InventoryItem` | `uint8 type` (1 монеты, 2 улучшение, 3 скин, 4 болид), `string code`, `int32 quantity`, `bool equipped` |
| `Achievement` | `string code`, `int64 unlockedAtUnixMs` |
| `ScoreEntry` | `int32 rank`, `int64 userId`, `string login`, `int32 score`, `int64 achievedAtUnixMs` |
| `FriendInfo` | `int64 userId`, `string login`, `bool isOnline`, `int32 roomId` (0 — не в комнате) |
| `RoomInfo` | `int32 roomId`, `string name`, `uint8 status`, `uint8 playerCount`, `uint8 maxPlayers`, `bool isPrivate`, `int64 hostUserId` |
| `RoomPlayer` | `int64 userId`, `string login`, `bool isHost` |
| `RaceResultEntry` | `int64 userId`, `string login`, `int32 place`, `int32 score`, `bool finished`, `int32 coinsEarned` |

Коды достижений: `first_race`, `first_win`, `score_1000`, `first_friend`.
Стартовый инвентарь: 500 монет, болид `classic` и скин `default` (оба надеты).

## Новые коды ошибок

| Код | Имя | Когда |
|-----|-----|-------|
| 8 | `HandshakeRequired` | запрос до `Hello` |
| 10 | `InvalidToken` | токен чужой, неизвестный, отозванный или истёкший |
| 11 | `InvalidCredentials` | неверный логин или пароль |
| 12 | `LoginTaken` | логин уже занят (без учёта регистра) |
| 13 | `WeakPassword` | пароль короче 6 или длиннее 128 символов |
| 14 | `TooManyAttempts` | 5 неудачных входов подряд — соединение закрывается |
| 20 | `UserNotFound` | нет пользователя с таким логином |
| 21 | `AlreadyFriends` | уже друзья |
| 22 | `NotFriends` | не друзья (удаление, приглашение) |
| 23 | `FriendOffline` | приглашённый друг не в сети |
| 24 | `CannotAddSelf` | попытка добавить себя |
| 30 | `RoomNotFound` | нет комнаты с таким id |
| 31 | `RoomFull` | комната заполнена |
| 32 | `AlreadyInRoom` | игрок уже в комнате |
| 33 | `NotInRoom` | действие требует быть в комнате |
| 34 | `NotRoomHost` | старт может дать только хост |
| 35 | `InvalidRoomState` | действие не подходит к статусу комнаты (гонка уже идёт и т.п.) |
| 36 | `NotEnoughPlayers` | для старта нужно минимум 2 игрока |
| 37 | `RoomAccessDenied` | приватная комната без приглашения |
| 38 | `AlreadySearching` | уже идёт быстрый поиск |
| 39 | `InvalidRoomSettings` | название длиннее 32 символов или игроков не 2–4 |

## Пример сессии

```
C→S  Hello(2)
S→C  Welcome(sessionId=1, heartbeatIntervalMs=5000)
C→S  Login("alice", "pass12345")
S→C  AuthSuccess(token="5VLhoC-7…", userId=1, login="Alice", expiresAt=…)
C→S  CreateRoom(token, "Трасса", 2, isPrivate=true)
S→C  RoomState(#1 «Трасса» 1/2 Waiting, [Alice (хост)])
C→S  InviteToRoom(token, "bob")
S→C  Ack(InviteToRoom, "Приглашение отправлено: bob.")
                                  ... Bob получает RoomInvite(1, "Трасса", 1, "Alice") и отправляет JoinRoom(token, 1)
S→C  RoomState(#1 «Трасса» 2/2 Waiting, [Alice (хост), Bob])
C→S  StartGame(token)
S→C  GameCountdown(1, 3)  →  RaceStarted(1, 180)
C→S  FinishRace(token, 1500)
S→C  Ack(FinishRace)  →  RaceResults(1, [Alice 1500 +200, Bob 800 +80])  →  AchievementUnlocked(first_win)
```

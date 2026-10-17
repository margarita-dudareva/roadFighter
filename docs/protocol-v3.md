# Протокол RoadFighter v3 — полная спецификация

Это **актуальный** документ: он описывает то, что сервер и клиент делают сейчас (`ProtocolConstants.Version = 3`),
и заменяет собой [protocol.md](protocol.md) (v1), [protocol2.md](protocol2.md) (v2) и [protocol3.md](protocol3.md)
(краткий список изменений) — их оставили как историю. Все коды, поля и тексты сверены с исходниками в
[server/Shared](../server/Shared) и обработчиками в [server/server](../server/server).

Обозначения: **C→S** — клиент серверу, **S→C** — сервер клиенту (ответ или push без запроса),
🔒 — запрос требует входа и первым полем содержит `string token`.

## 1. Транспорт и кадр

Транспорт — TCP (порт по умолчанию `7777`). Все многобайтовые числа — **big-endian**.

```
+----------------+--------------+----------------------+
| length: uint32 | type: uint16 | payload: length байт |
+----------------+--------------+----------------------+
       4 B             2 B
```

- `length` — длина **только payload**, без 6 байт заголовка.
- Максимальный payload — 64 KiB. Кадр с большим `length`, неизвестный тип пакета, обрезанный payload, лишние байты после
  последнего поля, некорректный UTF-8 — нарушение протокола: сервер отвечает `Error(ProtocolViolation)` и закрывает соединение.
- TCP не сохраняет границы сообщений: получатель накапливает байты и выделяет кадры по заголовку. Склеенные и
  разорванные кадры собираются корректно (`FrameDecoder`).

## 2. Типы данных

| Тип | Размер | Формат |
|-----|--------|--------|
| `bool` | 1 B | `0` или `1` |
| `uint8`, `uint16` | 1 B, 2 B | |
| `int32`, `int64` | 4 B, 8 B | знаковые |
| `string` | 2 + N | `uint16` длина в **байтах** + N байт UTF-8 (до 65535 байт) |
| `list<T>` | 2 + … | `uint16` количество + элементы подряд. Если количество больше, чем осталось байт payload, — нарушение протокола |

Перечисления передаются числом (`uint8` или `uint16`), см. [справочники](#7-справочники). Время `...UnixMs` — миллисекунды Unix (UTC);
`...Ms` — миллисекунды, `...Seconds` — секунды.

## 3. Соединение, сессия, heartbeat

1. Клиент подключается и первым сообщением отправляет `Hello(version)`. До успешного handshake сервер принимает только
   `Hello`, `Ping`, `Pong`, `Disconnect`; на остальное отвечает `Error(HandshakeRequired)`.
2. Версия не совпала — `Error(UnsupportedVersion)` и закрытие соединения. Иначе — `Welcome(sessionId, heartbeatIntervalMs)`.
   Повторный `Hello` — `Error(AlreadyAuthenticated)` («Handshake уже выполнен»).
3. Если клиентов уже `Server:MaxClients` (по умолчанию 64), новое соединение получает `Error(ServerFull)` и закрывается.
4. **Heartbeat.** Сервер шлёт `Ping` каждые `Server:HeartbeatInterval` (5 с), клиент обязан ответить `Pong` с тем же `timestamp`.
   Активностью считается **любой** входящий пакет. Если клиент молчит дольше `Server:ClientTimeout` (15 с), сервер отправляет
   `Disconnect("Heartbeat timeout")` и закрывает соединение. Если `Hello` не пришёл за `Server:HandshakeTimeout` (10 с) —
   `Disconnect("Handshake timeout")`. Клиент тоже может послать `Ping` — сервер ответит `Pong`.
5. **Выход.** Любая сторона отправляет `Disconnect(reason)` и закрывает сокет. Обрыв без `Disconnect` (RST, падение процесса)
   сервер тоже обрабатывает: закрывается только эта сессия, игрок убирается из комнаты и очереди поиска, онлайн-друзья получают
   его статус «офлайн».
6. Необработанная ошибка в обработчике закрывает только соединение этого клиента: `Error(Unknown)`.

Клиентский пакет, который клиент отправлять не должен (`Welcome`, `RoomState` и т. п.), получает `Error(UnexpectedPacket)`.

## 4. Авторизация и токен

1. `Hello` → `Welcome`.
2. `Register` или `Login` → `AuthSuccess` с токеном (`Register` сразу выполняет вход).
3. Каждый запрос 🔒 первым полем содержит `string token`. Сервер проверяет его **на каждом** запросе:
   - соединение не выполнило вход → `Error(NotAuthenticated)`;
   - токен чужой, выдуманный, отозванный или истёкший → `Error(InvalidToken)`.
4. Без входа доступны только `Hello`, `Ping`, `Pong`, `Echo`, `Disconnect`, `Register`, `Login`.

Токен — 32 случайных байта в base64url, живёт `Security:TokenLifetime` (12 ч), хранится в памяти сервера (после перезапуска сервера нужно
войти заново). Один пользователь — одно соединение: вход с другого соединения закрывает старое
(`Disconnect("Выполнен вход с другого устройства.")`). После `Security:MaxFailedLoginAttempts` (5) неудачных `Login` подряд соединение
закрывается с `Error(TooManyAttempts)`. Если игрок уже вошёл, повторный `Login`/`Register` — `Error(AlreadyAuthenticated)`.

Логин: 3–32 символа (буквы любого алфавита, цифры, `_`, `.`, `-`), без учёта регистра и пробелов по краям. Пароль: 6–128 символов.
На несуществующий логин и неверный пароль ответ **одинаковый** — `Error(InvalidCredentials)`, чтобы нельзя было перебором узнать,
какие логины зарегистрированы.

## 5. Сообщения

### 5.1 Соединение и служебные (0x000x – 0x002x)

| Код | Сообщение | Напр. | Поля | Ответ / примечание |
|-----|-----------|-------|------|--------------------|
| `0x0001` | `Hello` | C→S | `uint16 protocolVersion` | `Welcome` или `Error` |
| `0x0002` | `Welcome` | S→C | `int32 sessionId`, `int32 heartbeatIntervalMs` | |
| `0x0003` | `Disconnect` | C↔S | `string reason` | после него соединение закрывается |
| `0x0004` | `Error` | S→C | `uint16 code` ([ошибки](#8-коды-ошибок)), `string message` | `message` — текст для показа игроку |
| `0x0005` | `Ack` | S→C | `uint16 requestType`, `string message` | подтверждение запроса без отдельного ответа |
| `0x0010` | `Ping` | C↔S | `int64 timestamp` | в ответ `Pong` |
| `0x0011` | `Pong` | C↔S | `int64 timestamp` | копия из `Ping` |
| `0x0020` | `Echo` | C↔S | `string text` | сервер возвращает текст отправителю; доступен без входа |
| `0x0021` | `Chat` 🔒 | C→S | `string token`, `string text` | рассылается всем вошедшим как `ChatBroadcast` (включая отправителя) |
| `0x0022` | `ChatBroadcast` | S→C | `int64 senderId`, `string senderLogin`, `string text` | |

### 5.2 Регистрация и вход (0x003x)

| Код | Сообщение | Напр. | Поля | Ответ / примечание |
|-----|-----------|-------|------|--------------------|
| `0x0030` | `Register` | C→S | `string login`, `string password` | `AuthSuccess`; ошибки `InvalidLogin`, `WeakPassword`, `LoginTaken`, `AlreadyAuthenticated` |
| `0x0031` | `Login` | C→S | `string login`, `string password` | `AuthSuccess`; ошибки `InvalidCredentials`, `TooManyAttempts`, `AlreadyAuthenticated` |
| `0x0032` | `AuthSuccess` | S→C | `string token`, `int64 userId`, `string login`, `int64 expiresAtUnixMs` | `login` — в том виде, как сохранён при регистрации |
| `0x0033` | `Logout` 🔒 | C→S | `string token` | `Ack(Logout)`; токен аннулируется, соединение остаётся открытым |

### 5.3 Профиль, рекорды, достижения (0x004x)

| Код | Сообщение | Напр. | Поля | Ответ / примечание |
|-----|-----------|-------|------|--------------------|
| `0x0040` | `GetProfile` 🔒 | C→S | `string token` | `Profile` |
| `0x0041` | `Profile` | S→C | `int64 userId`, `string login`, `int32 coins`, `int32 bestScore`, `int32 racesPlayed`, `int32 wins`, `list<InventoryItem> inventory`, `list<Achievement> achievements` | `wins` — победы в гонках, где игроков больше одного |
| `0x0042` | `GetTopScores` 🔒 | C→S | `string token`, `int32 count` (ограничивается 1–100) | `TopScores` |
| `0x0043` | `TopScores` | S→C | `list<ScoreEntry>` | лучший результат **по очкам** каждого игрока |
| `0x0044` | `AchievementUnlocked` | S→C | `Achievement` | push |
| `0x0045` | `GetTrackRecords` 🔒 | C→S | `string token` | `TrackRecords` |
| `0x0046` | `TrackRecords` | S→C | `list<TrackRecordEntry>` | самый быстрый заезд на каждой трассе; трасс без заездов в списке нет; при равном времени рекорд у того, кто показал его раньше |
| `0x0047` | `GetOnlinePlayers` 🔒 | C→S | `string token` | `OnlinePlayers` |
| `0x0048` | `OnlinePlayers` | S→C | `list<OnlinePlayer>` | все, кто онлайн, **кроме запросившего**, по алфавиту без учёта регистра |
| `0x0049` | `FindPlayer` 🔒 | C→S | `string token`, `string query` | `PlayerFound` или `Error(UserNotFound)` / `Error(CannotAddSelf)` |
| `0x004A` | `PlayerFound` | S→C | `int64 userId`, `string login`, `bool isFriend`, `bool isOnline` | `query` ищется как ник (без учёта регистра), а если такого ника нет и запрос — число, то как id |

### 5.4 Друзья (0x005x)

Дружба взаимная и появляется **только после согласия** получателя заявки.

| Код | Сообщение | Напр. | Поля | Ответ / примечание |
|-----|-----------|-------|------|--------------------|
| `0x0050` | `AddFriend` 🔒 | C→S | `string token`, `string login` | отправляет **заявку**: `Ack(AddFriend)`; получателю, если он онлайн, — `FriendRequest`. Если получатель уже сам отправил заявку отправителю, дружба создаётся сразу: `FriendUpdate` обоим. Ошибки `UserNotFound`, `CannotAddSelf`, `AlreadyFriends`, `FriendRequestAlreadySent` |
| `0x0051` | `RemoveFriend` 🔒 | C→S | `string token`, `string login` | `FriendRemoved` отправителю запроса; второй стороне (если онлайн) — тоже `FriendRemoved`. Ошибки `UserNotFound`, `NotFriends` |
| `0x0052` | `GetFriends` 🔒 | C→S | `string token` | `FriendList` |
| `0x0053` | `FriendList` | S→C | `list<FriendInfo>` | в порядке добавления |
| `0x0054` | `FriendUpdate` | S→C | `FriendInfo` | push: появился новый друг; друг вошёл или вышел (онлайн-статус) |
| `0x0055` | `FriendRemoved` | S→C | `int64 userId`, `string login` | |
| `0x0056` | `GetFriendRequests` 🔒 | C→S | `string token` | `FriendRequestList` |
| `0x0057` | `FriendRequestList` | S→C | `list<FriendRequestInfo>` | входящие заявки, старые первыми; хранятся в БД, офлайн-игрок увидит их после входа |
| `0x0058` | `FriendRequest` | S→C | `FriendRequestInfo` | push: пришла новая заявка |
| `0x0059` | `RespondFriendRequest` 🔒 | C→S | `string token`, `int64 fromUserId`, `bool accept` | `accept = true`: оба получают `FriendUpdate` (отправитель — если онлайн), обоим выдаётся достижение `first_friend`. `accept = false`: заявка удаляется, ответ `Ack(RespondFriendRequest)`, отправитель ничего не получает. Нет такой заявки — `Error(FriendRequestNotFound)` |

### 5.5 Лобби и комнаты (0x006x)

| Код | Сообщение | Напр. | Поля | Ответ / примечание |
|-----|-----------|-------|------|--------------------|
| `0x0060` | `ListRooms` 🔒 | C→S | `string token` | `RoomList` |
| `0x0061` | `RoomList` | S→C | `list<RoomInfo>` | только открытые комнаты (приватные и комнаты быстрого поиска не показываются) |
| `0x0062` | `CreateRoom` 🔒 | C→S | `string token`, `string name`, `uint8 maxPlayers` (2–4), `bool isPrivate`, `uint8 track` (1–6) | `RoomState`; пустое имя заменяется на «Комната <логин>»; ошибки `InvalidRoomSettings`, `AlreadyInRoom`, `AlreadySearching` |
| `0x0063` | `JoinRoom` 🔒 | C→S | `string token`, `int32 roomId` | `RoomState` всем в комнате; ошибки `RoomNotFound`, `RoomFull`, `InvalidRoomState` (идёт гонка), `RoomAccessDenied` (приватная без приглашения), `AlreadyInRoom`, `AlreadySearching` |
| `0x0064` | `LeaveRoom` 🔒 | C→S | `string token` | `RoomLeft`; остальным — `RoomState`; ошибка `NotInRoom` |
| `0x0065` | `RoomState` | S→C | `RoomInfo room`, `list<RoomPlayer> players` | рассылается **всем игрокам комнаты** при любом изменении (вход, выход, смена хоста, смена статуса) |
| `0x0066` | `RoomLeft` | S→C | `int32 roomId`, `string reason` | игрок покинул комнату: сам («вы вышли из комнаты»), по отключению или его удалил хозяин («хозяин удалил вас из команды») |
| `0x0067` | `QuickMatch` 🔒 | C→S | `string token`, `uint8 track` | игрок встаёт в очередь: `Ack(QuickMatch)`. Если в очереди кто-то был, игрок сводится со **случайным** из очереди, создаётся приватная комната «Быстрая игра» на двоих **на трассе того, кто стоял в очереди**, и отсчёт стартует автоматически (оба получают `RoomState`). Ошибки `InvalidRoomSettings`, `AlreadyInRoom`, `AlreadySearching` |
| `0x0068` | `CancelQuickMatch` 🔒 | C→S | `string token` | `Ack`; не в очереди — `Error(InvalidRoomState)` |
| `0x0069` | `InviteToRoom` 🔒 | C→S | `string token`, `string friendLogin` | `Ack(InviteToRoom)`; другу — `RoomInvite`. Звать можно только **друзей, которые онлайн**, и только в свою текущую комнату, где есть свободное место. Ошибки `NotInRoom`, `UserNotFound`, `NotFriends`, `FriendOffline`, `RoomFull` |
| `0x006A` | `RoomInvite` | S→C | `int32 roomId`, `string roomName`, `int64 fromUserId`, `string fromLogin` | push другу. Принять — отправить `JoinRoom` с этим `roomId` (в приватную комнату по приглашению пускают) |
| `0x006B` | `KickFromRoom` 🔒 | C→S | `string token`, `int64 userId` | хозяин удаляет игрока: хозяину — `Ack(KickFromRoom)`, удалённому — `RoomLeft`, остальным — `RoomState`. Только хозяин и только пока гонка не началась. Ошибки `NotInRoom`, `NotRoomHost`, `InvalidRoomState` (удалить себя нельзя, гонка идёт). В приватную комнату удалённый вернётся только по новому приглашению |

Если хозяин выходит, хозяином становится следующий игрок. Пустая комната удаляется. Игрок может быть только в одной комнате и не может
одновременно стоять в очереди быстрого поиска.

### 5.6 Игра в комнате (0x007x)

| Код | Сообщение | Напр. | Поля | Ответ / примечание |
|-----|-----------|-------|------|--------------------|
| `0x0070` | `StartGame` 🔒 | C→S | `string token` | только хозяин, статус `Waiting`, минимум 2 игрока; ошибки `NotInRoom`, `NotRoomHost`, `InvalidRoomState`, `NotEnoughPlayers`. Всем в комнате — `GameCountdown` и `RoomState` |
| `0x0071` | `GameCountdown` | S→C | `int32 roomId`, `int32 seconds` | push (по умолчанию 3 с) |
| `0x0072` | `RaceStarted` | S→C | `int32 roomId`, `int32 timeLimitSeconds` | push, статус комнаты `Racing` (лимит по умолчанию 180 с) |
| `0x0073` | `FinishRace` 🔒 | C→S | `string token`, `int32 score` | `Ack(FinishRace)`; ошибки `NotInRoom`, `InvalidRoomState` (гонка не идёт или игрок уже финишировал). `score` ограничивается `Game:MaxScore` (1 000 000) |
| `0x0074` | `RaceResults` | S→C | `int32 roomId`, `list<RaceResultEntry>` | итоги; результаты уже сохранены в БД, монеты начислены |

Статусы комнаты: `Waiting (0) → Countdown (1) → Racing (2) → Waiting`. Отсчёт отменяется, если до старта в комнате остался один игрок.
Каждая комната работает в своём игровом цикле (тик 50 мс), поэтому несколько гонок идут параллельно.

## 6. Структуры

| Структура | Поля |
|-----------|------|
| `InventoryItem` | `uint8 type` (`ItemType`), `string code`, `int32 quantity`, `bool equipped` |
| `Achievement` | `string code`, `int64 unlockedAtUnixMs` |
| `ScoreEntry` | `int32 rank`, `int64 userId`, `string login`, `int32 score`, `int64 achievedAtUnixMs` |
| `TrackRecordEntry` | `uint8 track`, `int64 userId`, `string login`, `int32 raceTimeMs`, `int64 achievedAtUnixMs` |
| `FriendInfo` | `int64 userId`, `string login`, `bool isOnline`, `int32 roomId` (0 — не в комнате) |
| `FriendRequestInfo` | `int64 fromUserId`, `string fromLogin` |
| `OnlinePlayer` | `int64 userId`, `string login`, `bool isFriend` |
| `RoomInfo` | `int32 roomId`, `string name`, `uint8 status` (`RoomStatus`), `uint8 playerCount`, `uint8 maxPlayers`, `bool isPrivate`, `int64 hostUserId`, `uint8 track` |
| `RoomPlayer` | `int64 userId`, `string login`, `bool isHost` |
| `RaceResultEntry` | `int64 userId`, `string login`, `int32 place`, `int32 score`, `bool finished`, `int32 coinsEarned`, `int32 raceTimeMs` |

`RaceResultEntry.raceTimeMs` — время заезда, у не доехавших (`finished = false`) равно `0`. Время **измеряет сервер**: от сигнала
`RaceStarted` до получения `FinishRace`; клиент его не присылает.

## 7. Справочники

**`Track`** (`uint8`) — трассы, значения совпадают с папками `assets/categories/road`:

| Значение | Трасса | Папка |
|----------|--------|-------|
| 1 | Пригород | `suburbs` |
| 2 | Лес | `forest` |
| 3 | Мост | `bridge` |
| 4 | Пляж | `beach` |
| 5 | Горная дорога | `mountain` |
| 6 | Сельская местность | `countryside` |

**`RoomStatus`** (`uint8`): `0` Waiting, `1` Countdown, `2` Racing.

**`ItemType`** (`uint8`): `1` монеты, `2` улучшение, `3` скин, `4` болид. Для монет `quantity` — баланс, для улучшений — уровень.

**Коды предметов:** `coins`, `classic` (стартовый болид), `default` (стартовый скин). Стартовый инвентарь: 500 монет, болид `classic`
и скин `default` (оба надеты).

**Коды достижений:** `first_race` (первый финиш), `first_win` (победа в гонке с несколькими игроками), `score_1000` (результат от 1000 очков),
`first_friend` (первый друг, выдаётся обоим).

## 8. Коды ошибок

| Код | Имя | Когда |
|-----|-----|-------|
| 0 | `Unknown` | внутренняя ошибка сервера (соединение закрывается) |
| 1 | `ProtocolViolation` | битый кадр или payload (соединение закрывается) |
| 2 | `UnsupportedVersion` | версия протокола в `Hello` не совпадает (соединение закрывается) |
| 3 | `NotAuthenticated` | запрос 🔒 без входа |
| 4 | `AlreadyAuthenticated` | повторный `Hello`, `Login` или `Register` |
| 5 | `InvalidLogin` | логин не подходит под правила |
| 6 | `ServerFull` | достигнут `Server:MaxClients` (соединение закрывается) |
| 7 | `UnexpectedPacket` | пакет, который клиент отправлять не должен |
| 8 | `HandshakeRequired` | запрос до `Hello` |
| 10 | `InvalidToken` | токен чужой, неизвестный, отозванный или истёкший |
| 11 | `InvalidCredentials` | неверный логин или пароль |
| 12 | `LoginTaken` | логин уже занят (без учёта регистра) |
| 13 | `WeakPassword` | пароль короче 6 или длиннее 128 символов |
| 14 | `TooManyAttempts` | 5 неудачных входов подряд (соединение закрывается) |
| 20 | `UserNotFound` | нет пользователя с таким ником или id |
| 21 | `AlreadyFriends` | уже друзья |
| 22 | `NotFriends` | не друзья (удаление, приглашение) |
| 23 | `FriendOffline` | приглашённый друг не в сети |
| 24 | `CannotAddSelf` | заявка или поиск самого себя |
| 25 | `FriendRequestAlreadySent` | заявка этому игроку уже отправлена |
| 26 | `FriendRequestNotFound` | нет входящей заявки от этого игрока |
| 30 | `RoomNotFound` | нет комнаты с таким id |
| 31 | `RoomFull` | в комнате нет свободных мест |
| 32 | `AlreadyInRoom` | игрок уже в комнате |
| 33 | `NotInRoom` | действие требует быть в комнате |
| 34 | `NotRoomHost` | действие только для хозяина (старт, удаление игрока) |
| 35 | `InvalidRoomState` | действие не подходит к статусу комнаты или очереди |
| 36 | `NotEnoughPlayers` | для старта нужно минимум 2 игрока |
| 37 | `RoomAccessDenied` | приватная комната без приглашения |
| 38 | `AlreadySearching` | уже идёт быстрый поиск |
| 39 | `InvalidRoomSettings` | имя длиннее 32 символов, игроков не 2–4 или трасса не 1–6 |

## 9. Правила игры

- **Итоги гонки.** Гонка заканчивается, когда финишировали все или истёк лимит времени. Не доехавшие: `finished = false`, 0 очков,
  0 монет, в рекорды не попадают. Места — по убыванию счёта, при равенстве раньше финишировавший выше.
- **Монеты.** За финиш `score / 10` (`Game:ScorePerCoin`), победителю в гонке с несколькими игроками ещё `+50` (`Game:WinBonusCoins`).
  Сервер сохраняет результаты в БД, затем рассылает `RaceResults`, после них — `AchievementUnlocked`.
- **Два рейтинга.** `TopScores` — лучший результат по **очкам**, `TrackRecords` — самое быстрое **время** на каждой трассе. Места в
  гонке определяются по очкам, рекорд трассы — по времени.
- **Команда в клиенте.** «Команда» — это закрытая комната на двоих: клиент создаёт её при первом приглашении друга и использует
  `InviteToRoom`, `RoomInvite`, `JoinRoom`, `KickFromRoom`, `LeaveRoom`.

## 10. Примеры

`Echo("abc")` на проводе:

```
00 00 00 05   00 20   00 03 61 62 63
 length = 5   Echo    "abc"
```

Закрытая комната на двоих и гонка:

```
C→S  Hello(3)
S→C  Welcome(sessionId=1, heartbeatIntervalMs=5000)
C→S  Login("alice", "pass12345")
S→C  AuthSuccess(token="5VLhoC-7…", userId=1, login="Alice", expiresAtUnixMs=…)
C→S  CreateRoom(token, "Команда", 2, isPrivate=true, track=1)
S→C  RoomState(#1 «Команда» 1/2 Waiting, [Alice (хост)])
C→S  InviteToRoom(token, "bob")
S→C  Ack(InviteToRoom, "Приглашение отправлено: bob.")
         ... Bob получает RoomInvite(1, "Команда", 1, "Alice") и отправляет JoinRoom(token, 1)
S→C  RoomState(#1 «Команда» 2/2 Waiting, [Alice (хост), Bob])
C→S  StartGame(token)
S→C  GameCountdown(1, 3)  →  RaceStarted(1, 180)
C→S  FinishRace(token, 1500)
S→C  Ack(FinishRace)  →  RaceResults(1, [Alice 1 место, 1500 очков, +200 монет; Bob …])  →  AchievementUnlocked(first_win)
```

Заявка в друзья:

```
Alice  C→S  AddFriend(token, "bob")             Alice  S→C  Ack(AddFriend, "Заявка отправлена: bob.")
Bob    S→C  FriendRequest(fromUserId=1, "Alice")
Bob    C→S  RespondFriendRequest(token, fromUserId=1, accept=true)
Bob    S→C  FriendUpdate(Alice)                 Alice  S→C  FriendUpdate(Bob)
Alice, Bob  S→C  AchievementUnlocked(first_friend)
```

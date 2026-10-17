# RoadFighter

Сетевая игра RoadFighter. Реализована серверная часть: TCP-сервер на `System.Net.Sockets.Socket`,
бинарный протокол с фреймингом и heartbeat, PostgreSQL, регистрация/вход с токенами,
друзья, лобби с комнатами и быстрым поиском, несколько параллельных игр, консольный тест-клиент.

## Структура

```
RoadFighter.sln
├── server/
│   ├── server/                    игровой сервер (server.csproj)
│   │   ├── Networking/            TcpServer — Bind / Listen / Accept-цикл
│   │   ├── Sessions/              ClientSession (receive / send / heartbeat), SessionManager, PresenceService
│   │   ├── Handlers/              MessageRouter (проверка токена) + обработчики по темам
│   │   ├── Services/              регистрация/вход, друзья, достижения, итоги гонок
│   │   ├── Games/                 GameManager, GameSession (комната со своим игровым циклом)
│   │   ├── Security/              PBKDF2, AES-GCM + HMAC для логина, токены, ключи
│   │   ├── Data/                  Schema.sql, инициализация БД, репозитории (Npgsql)
│   │   ├── Hosting/               Generic Host, регистрация зависимостей
│   │   └── appsettings.json       настройки сервера
│   ├── Shared/                    протокол, общий для сервера и клиентов (Shared.csproj)
│   │   ├── Protocol/              PacketType, Packet, константы, ErrorCode
│   │   ├── Framing/               FrameEncoder / FrameDecoder — [длина 4][тип 2][payload]
│   │   ├── Serialization/         PayloadWriter / PayloadReader (big-endian, списки)
│   │   ├── Messages/              типизированные сообщения + MessageSerializer
│   │   └── Networking/            PacketConnection — пакетное соединение поверх Socket
│   └── TestClient/                консольный клиент для ручной отладки протокола
├── tests/
│   ├── RoadFighter.Shared.Tests/  юнит-тесты фрейминга и сериализации
│   └── RoadFighter.Server.Tests/  интеграционные тесты сервера (реальные сокеты + PostgreSQL)
├── docs/protocol.md               спецификация протокола v1 (кадр, типы данных, heartbeat)
├── docs/protocol2.md              изменения v2: авторизация, друзья, лобби, игры
└── assets/                        графика
```

## Требования

- .NET SDK 9.0+
- PostgreSQL (проверено на 18 из Homebrew). Пользователю БД нужно право `CREATEDB`:
  при первом запуске сервер сам создаёт базу `roadfighter` и таблицы.

По умолчанию сервер подключается к `Host=localhost;Port=5432;Database=roadfighter` под именем
пользователя ОС без пароля — так работает Postgres из Homebrew. Для другой установки задайте свою
строку подключения, не меняя `appsettings.json`:

```bash
export RF_Database__ConnectionString="Host=localhost;Port=5432;Database=roadfighter;Username=postgres;Password=..."
```

## Запуск

```bash
# сервер (порт 7777 по умолчанию)
dotnet run --project server/server

# параметры можно переопределить без правки appsettings.json
dotnet run --project server/server -- --Server:Port=9000 --Game:CountdownDuration=00:00:01

# тест-клиент (в отдельных терминалах можно запустить сколько угодно)
dotnet run --project server/TestClient -- 127.0.0.1 7777
```

Настройки — `server/server/appsettings.json`, секции `Server`, `Database`, `Security`, `Game`
(также переменные окружения с префиксом `RF_`, например `RF_Server__Port=9000`).

### Ключи шифрования

Логины в БД зашифрованы AES-256, а для поиска хранится их HMAC. Ключи в репозиторий не попадают:
если они не заданы в `Security:EncryptionKey` / `Security:LoginHashKey`, сервер при первом запуске
генерирует их в `~/.roadfighter/keys.json` (права 600). **Не удаляйте этот файл** — без него
существующие пользователи не смогут войти. У каждого разработчика своя локальная БД и свои ключи.

## Клиент: бета-режим

Чтобы не вводить логин и пароль при каждом запуске, клиент можно запустить в бета-режиме:
он сам войдёт тестовым аккаунтом (создаст его, если нет) и сразу откроет лобби. Сервер должен быть запущен.

```bash
dotnet run --project client/Client -- --beta          # аккаунт «Beta»
dotnet run --project client/Client -- --beta=Rita    # другое имя — можно запустить несколько клиентов
```

Те же варианты есть в профилях запуска `Beta` и `Beta (второй игрок)` (`client/Client/Properties/launchSettings.json`).
Адрес сервера — переменная `RF_SERVER=host:port` (по умолчанию `127.0.0.1:7777`).

## Тест-клиент

После `connect` клиент сам отправляет Hello. Токен после входа запоминается и подставляется
во все команды; приглашение показывает, кто вошёл: `Alice@127.0.0.1:7777 >`.

```
register Alice pass12345        регистрация (сразу вход)
login Alice pass12345           вход
profile | top                   профиль (монеты, инвентарь, достижения) | таблица рекордов
addfriend bob | friends         добавить друга | список с онлайн-статусом
rooms                           список комнат
create Трасса 2 private         создать комнату (на 2 игроков, только по приглашению)
invite bob                      пригласить друга — у него появится «join <id>»
join 1 | leave                  войти | выйти
quick | unquick                 быстрый поиск случайного соперника | отмена
start | finish 1500             старт гонки (хост) | финиш с очками
token garbage                   подставить неверный токен — сервер отклонит команды
burst 5 test | slow abc 100     проверка склейки и разрыва кадров
raw 0x0020 0003616263           произвольный кадр (тип + payload в hex)
help                            все команды
```

## Тесты

```bash
dotnet test
```

Серверные тесты используют локальный PostgreSQL: на каждый тест создаётся временная база
`rf_test_<guid>` и удаляется после него. Другой сервер БД — через переменную
`ROADFIGHTER_TEST_DB` (строка подключения пользователя с правом `CREATEDB`).

## Статус задач

| Задача | Критерий приёмки | Чем проверено |
|--------|------------------|---------------|
| TCP-сервер на Socket: Bind/Listen/Accept, async на клиента | Подключаются 3+ клиента одновременно | `TcpServerTests.MultipleClients_*` |
| Фрейминг `[длина 4][тип 2][payload]`, сериализация в Shared | Пакеты не склеиваются и не рвутся | `FramingTests`, `TcpServerTests.CoalescedAndFragmentedFrames_*` |
| Ping/heartbeat, обработка отключения клиента | Отвал клиента не роняет сервер | `HeartbeatTests`, `DisconnectHandlingTests` |
| Консольный тест-клиент | Можно слать любые команды руками | `server/TestClient` |
| БД: users, friends, scores, achievements, inventory | Схема создаётся при старте сервера | `DatabaseAndAuthTests.Schema_IsCreatedOnServerStart` |
| Регистрация/вход: PBKDF2 + соль, логин — AES + хэш | В БД нет открытых паролей | `DatabaseAndAuthTests.Database_ContainsNoPlaintext*`, `SecurityTests` |
| Сессия: токен после входа, проверка на каждом запросе | Без входа команды отклоняются | `DatabaseAndAuthTests.Commands_WithoutLogin_*`, `TokenIsCheckedOnEveryRequest` |
| Менеджер игр: GameSession на комнату | 2+ комнаты живут одновременно | `LobbyAndGamesTests.TwoRooms_RaceAtTheSameTime` |
| Лобби: список, создать/войти, приглашение, быстрый поиск | Два клиента попадают в одну комнату | `LobbyAndGamesTests.CreateListJoin_*`, `QuickMatch_*` |
| Друзья: добавить по логину, онлайн-статус, приглашение | Приглашение доходит другу | `FriendsTests.Invite_ReachesFriend_*`, `OnlineStatus_*` |

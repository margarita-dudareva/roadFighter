# RoadFighter

Сетевая игра RoadFighter. Сейчас реализована серверная база: TCP-сервер на `System.Net.Sockets.Socket`,
бинарный протокол с фреймингом, heartbeat и консольный тест-клиент.

## Структура

```
RoadFighter.sln
├── server/
│   ├── server/                    игровой сервер (server.csproj)
│   │   ├── Networking/            TcpServer — Bind / Listen / Accept-цикл
│   │   ├── Sessions/              ClientSession (receive / send / heartbeat), SessionManager
│   │   ├── Handlers/              обработка входящих сообщений
│   │   ├── Hosting/               интеграция с Generic Host (конфиг, логи, Ctrl+C)
│   │   └── appsettings.json       настройки сервера
│   ├── Shared/                    протокол, общий для сервера и клиентов (Shared.csproj)
│   │   ├── Protocol/              PacketType, Packet, константы, ErrorCode
│   │   ├── Framing/               FrameEncoder / FrameDecoder — [длина 4][тип 2][payload]
│   │   ├── Serialization/         PayloadWriter / PayloadReader (big-endian)
│   │   ├── Messages/              типизированные сообщения + MessageSerializer
│   │   └── Networking/            PacketConnection — пакетное соединение поверх Socket
│   └── TestClient/                консольный клиент для ручной отладки протокола
├── tests/
│   ├── RoadFighter.Shared.Tests/  юнит-тесты фрейминга и сериализации
│   └── RoadFighter.Server.Tests/  интеграционные тесты сервера на реальных сокетах
├── docs/protocol.md               спецификация протокола
└── assets/                        графика
```

## Требования

.NET SDK 9.0+

## Запуск

```bash
# сервер (порт 7777 по умолчанию)
dotnet run --project server/server

# параметры можно переопределить без правки appsettings.json
dotnet run --project server/server -- --Server:Port=9000 --Server:HeartbeatInterval=00:00:02

# тест-клиент (в отдельных терминалах можно запустить сколько угодно)
dotnet run --project server/TestClient -- 127.0.0.1 7777
```

Настройки сервера — `server/server/appsettings.json`, секция `Server`
(также переменные окружения `RF_Server__Port=9000`).

## Тест-клиент

```
hello Alice          handshake
echo привет          сервер вернёт текст
chat всем привет     увидят все подключённые клиенты
ping                 покажет RTT
burst 5 test         5 кадров одним Send — проверка склейки
slow abc 100         кадр по 1 байту раз в 100 мс — проверка разрыва
raw 0x0020 0003616263   произвольный кадр (тип + payload в hex)
bytes FFFFFFFF0000   мусор без фрейминга — сервер отключит только этого клиента
autopong off         перестать отвечать на Ping — сервер отключит по таймауту
drop                 оборвать соединение (RST)
help                 все команды
```

## Тесты

```bash
dotnet test
```

## Статус задач

| #   | Задача                                                     | Критерий приёмки                       | Чем проверено |
|-----|------------------------------------------------------------|----------------------------------------|---------------|
| 1.1 | TCP-сервер на Socket: Bind/Listen/Accept, async на клиента | Подключаются 3+ клиента одновременно   | `TcpServerTests.MultipleClients_*`, `Chat_*` |
| 1.2 | Фрейминг `[длина 4][тип 2][payload]`, сериализация в Shared | Пакеты не склеиваются и не рвутся      | `FramingTests`, `TcpServerTests.CoalescedAndFragmentedFrames_*` |
| 1.3 | Ping/heartbeat, обработка отключения клиента                | Отвал клиента не роняет сервер         | `HeartbeatTests`, `DisconnectHandlingTests` |
| 1.4 | Консольный тест-клиент                                      | Можно слать любые команды руками       | `server/TestClient` (`raw`, `bytes`, …) |

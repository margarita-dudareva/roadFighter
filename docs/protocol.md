# Сетевой протокол RoadFighter (v1)

Транспорт — TCP. Все многобайтовые числа — **big-endian** (сетевой порядок байт).

## Кадр

```
+----------------+--------------+---------------------+
| length: uint32 | type: uint16 | payload: length байт |
+----------------+--------------+---------------------+
       4 B             2 B
```

- `length` — длина **только payload**, без 6 байт заголовка.
- Максимальный payload — 64 KiB (`ProtocolConstants.MaxPayloadSize`). Кадр с большим `length`
  считается нарушением протокола: сервер отвечает `Error(ProtocolViolation)` и закрывает соединение.
- TCP не сохраняет границы сообщений, поэтому получатель накапливает байты и выделяет кадры
  по заголовку (`FrameDecoder`): склеенные и разорванные кадры собираются корректно.

## Типы данных в payload

| Тип      | Размер | Формат                                    |
|----------|--------|-------------------------------------------|
| `bool`   | 1 B    | `0` или `1`                               |
| `uint16` | 2 B    |                                           |
| `int32`  | 4 B    |                                           |
| `int64`  | 8 B    |                                           |
| `float`  | 4 B    | IEEE 754                                  |
| `string` | 2 + N  | `uint16` длина в байтах + N байт UTF-8    |

Лишние байты в конце payload и некорректный UTF-8 — нарушение протокола.

## Сообщения

| Код      | Тип             | Направление | Поля                                             |
|----------|-----------------|-------------|--------------------------------------------------|
| `0x0001` | `Hello`         | C → S       | `uint16 protocolVersion`, `string playerName`    |
| `0x0002` | `Welcome`       | S → C       | `int32 sessionId`, `int32 heartbeatIntervalMs`   |
| `0x0003` | `Disconnect`    | C ↔ S       | `string reason`                                  |
| `0x0004` | `Error`         | S → C       | `uint16 code` (см. `ErrorCode`), `string message`|
| `0x0010` | `Ping`          | C ↔ S       | `int64 timestamp`                                |
| `0x0011` | `Pong`          | C ↔ S       | `int64 timestamp` (копия из Ping)                |
| `0x0020` | `Echo`          | C ↔ S       | `string text`                                    |
| `0x0021` | `Chat`          | C → S       | `string text`                                    |
| `0x0022` | `ChatBroadcast` | S → C       | `int32 senderId`, `string senderName`, `string text` |

Диапазон `0x0100+` зарезервирован под игровую логику.

## Жизненный цикл соединения

1. Клиент подключается и отправляет `Hello`. До успешного handshake сервер принимает только
   `Hello`, `Ping`, `Pong`, `Disconnect`; на остальное отвечает `Error(NotAuthenticated)`.
2. Сервер отвечает `Welcome` (или `Error` — несовместимая версия закрывает соединение,
   некорректное имя — нет).
3. Heartbeat: сервер шлёт `Ping` каждые `HeartbeatInterval` (5 с), клиент обязан ответить `Pong`.
   Активностью считается **любой** входящий пакет. Если клиент молчит дольше `ClientTimeout` (15 с),
   сервер отправляет `Disconnect("Heartbeat timeout")` и закрывает соединение.
   Если `Hello` не пришёл за `HandshakeTimeout` (10 с) — `Disconnect("Handshake timeout")`.
4. Выход: любая сторона отправляет `Disconnect` и закрывает сокет. Обрыв без `Disconnect`
   (RST, падение процесса) сервер тоже обрабатывает — закрывается только эта сессия.

## Пример

`Echo("abc")`:

```
00 00 00 05   00 20   00 03 61 62 63
 length = 5   Echo    "abc"
```

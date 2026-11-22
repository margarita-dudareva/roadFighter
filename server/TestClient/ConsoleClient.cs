using System.Globalization;
using System.Net.Sockets;
using RoadFighter.Shared.Framing;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.TestClient;

/// <summary>
/// Интерактивный клиент для ручной отладки протокола: позволяет отправлять как
/// корректные сообщения, так и произвольные/битые кадры.
/// </summary>
internal sealed class ConsoleClient(string host, int port) : IDisposable
{
    private const string HelpText = """
        Соединение:
          connect [host] [port]   подключиться (Hello отправляется автоматически)
          ping                    Ping серверу, в ответе будет RTT
          echo <текст>            Echo — сервер вернёт текст (работает без входа)
          bye [причина]           штатно выйти (Disconnect)
          drop                    оборвать соединение без Disconnect (RST)

        Аккаунт:
          register <логин> <пароль>   регистрация (сразу выполняет вход)
          login <логин> <пароль>      вход
          logout                      выход из аккаунта
          token [значение]            показать токен / подставить свой (проверка чужого токена)
          profile                     монеты, рекорд, инвентарь, достижения
          top [n]                     таблица рекордов

        Друзья:
          friends                 список друзей с онлайн-статусом
          addfriend <логин>       добавить в друзья
          unfriend <логин>        удалить из друзей
          invite <логин>          пригласить друга в свою комнату
          chat <текст>            сообщение в общий чат

        Лобби и игра:
          rooms                               список открытых комнат
          create <название> [2-4] [private] [track:1-6]   создать комнату (трассы: 1 пригород, 2 лес, 3 мост, 4 пляж, 5 горы, 6 село)
          join <id>                           войти в комнату (в т.ч. по приглашению)
          leave                               выйти из комнаты
          say <текст>                         сообщение в чат своей комнаты
          quick [1-6] | unquick               быстрый поиск соперника (трасса) / отмена
          requests                            входящие заявки в друзья
          accept <id> | decline <id>          принять / отклонить заявку (id отправителя из requests)
          find <ник или id>                   найти игрока
          online                              игроки онлайн
          records                             рекорды трасс — самые быстрые заезды
          start                               запустить гонку (только хост)
          drive [секунды]                     газ в пол (ввод 30 раз в секунду); финиш и время считает сервер
          tracktop <1-6> [n]                  топ трассы по времени (по умолчанию 10)

        Отладка фрейминга:
          hello                   отправить Hello вручную
          raw <тип> [hex]         кадр с любым типом и payload, тип: Echo | 32 | 0x0020
          bytes <hex>             сырые байты без заголовка (мусор для сервера)
          burst <n> <текст>       n Echo-кадров одним Send — проверка склейки
          slow <текст> [мс]       Echo-кадр по 1 байту с паузой — проверка разрыва
          hex <текст>             показать строку в формате протокола (для raw)

        Настройки:
          autopong on|off         автоматически отвечать на Ping сервера
          heartbeat on|off        показывать Ping/Pong heartbeat
          help                    эта справка
          quit                    выход
        """;

    private static readonly string[] Commands =
    [
        "connect", "ping", "echo", "bye", "drop",
        "register", "login", "logout", "token", "profile", "top", "records", "online", "find", "requests", "accept", "decline",
        "friends", "addfriend", "unfriend", "invite", "chat",
        "rooms", "create", "join", "leave", "say", "quick", "unquick", "start", "drive", "tracktop",
        "hello", "raw", "bytes", "burst", "slow", "hex", "autopong", "heartbeat", "help", "quit",
    ];

    private readonly ConsoleUi _ui = new(Commands);
    private string _host = host;
    private int _port = port;
    private PacketConnection? _connection;
    private CancellationTokenSource? _receiveCts;
    private volatile bool _autoPong = true;
    private volatile bool _showHeartbeat;
    private int _inputSeq;
    private volatile string? _token;
    private volatile string? _login;

    public async Task RunAsync()
    {
        PrintHelp();
        await ConnectAsync();

        while (_ui.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            try
            {
                if (!await ExecuteAsync(line))
                {
                    break;
                }
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException
                                           or InvalidOperationException or SocketException
                                           or ObjectDisposedException or IOException)
            {
                Print(ConsoleColor.Red, $"Ошибка: {ex.Message}");
            }
        }

        await QuitAsync();
    }

    public void Dispose() => CloseConnection(abort: false);

    private async Task<bool> ExecuteAsync(string line)
    {
        var (command, rest) = SplitFirst(line);
        switch (command.ToLowerInvariant())
        {
            case "help" or "?":
                PrintHelp();
                break;

            case "connect":
                var (hostArg, portArg) = SplitFirst(rest);
                _host = hostArg.Length > 0 ? hostArg : _host;
                _port = portArg.Length > 0 ? int.Parse(portArg, CultureInfo.InvariantCulture) : _port;
                await ConnectAsync();
                break;

            case "hello":
                await SendAsync(new HelloMessage(ProtocolConstants.Version));
                break;

            case "register" or "login":
                var (login, password) = SplitFirst(RequireArgument(rest, "логин"));
                RequireArgument(password, "пароль");
                await SendAsync(command.Equals("register", StringComparison.OrdinalIgnoreCase)
                    ? new RegisterMessage(login, password)
                    : new LoginMessage(login, password));
                break;

            case "logout":
                await SendAsync(new LogoutMessage(Token));
                break;

            case "token":
                if (rest.Length > 0)
                {
                    _token = rest;
                }

                Print(ConsoleColor.Yellow, $"Токен: {_token ?? "(нет — выполните login)"}");
                break;

            case "profile":
                await SendAsync(new GetProfileMessage(Token));
                break;

            case "requests":
                await SendAsync(new GetFriendRequestsMessage(Token));
                break;

            case "accept":
            case "decline":
                await SendAsync(new RespondFriendRequestMessage(Token, long.Parse(rest, CultureInfo.InvariantCulture), command.Equals("accept", StringComparison.OrdinalIgnoreCase)));
                break;

            case "find":
                await SendAsync(new FindPlayerMessage(Token, rest));
                break;

            case "online":
                await SendAsync(new GetOnlinePlayersMessage(Token));
                break;

            case "records":
                await SendAsync(new GetTrackRecordsMessage(Token));
                break;

            case "top":
                await SendAsync(new GetTopScoresMessage(Token, rest.Length > 0 ? int.Parse(rest, CultureInfo.InvariantCulture) : 10));
                break;

            case "tracktop":
            {
                var (trackArg, countArg) = SplitFirst(rest);
                var track = (Track)byte.Parse(RequireArgument(trackArg, "трасса"), CultureInfo.InvariantCulture);
                await SendAsync(new GetTrackTopMessage(Token, track, countArg.Length > 0 ? int.Parse(countArg, CultureInfo.InvariantCulture) : 10));
                break;
            }

            case "friends":
                await SendAsync(new GetFriendsMessage(Token));
                break;

            case "addfriend":
                await SendAsync(new AddFriendMessage(Token, RequireArgument(rest, "логин")));
                break;

            case "unfriend":
                await SendAsync(new RemoveFriendMessage(Token, RequireArgument(rest, "логин")));
                break;

            case "invite":
                await SendAsync(new InviteToRoomMessage(Token, RequireArgument(rest, "логин")));
                break;

            case "rooms":
                await SendAsync(new ListRoomsMessage(Token));
                break;

            case "create":
                await SendAsync(ParseCreateRoom(rest));
                break;

            case "join":
                await SendAsync(new JoinRoomMessage(Token, int.Parse(RequireArgument(rest, "id"), CultureInfo.InvariantCulture)));
                break;

            case "leave":
                await SendAsync(new LeaveRoomMessage(Token));
                break;

            case "quick":
                await SendAsync(new QuickMatchMessage(Token, rest.Length > 0 ? (Track)byte.Parse(rest, CultureInfo.InvariantCulture) : Track.Suburbs));
                break;

            case "unquick":
                await SendAsync(new CancelQuickMatchMessage(Token));
                break;

            case "start":
                await SendAsync(new StartGameMessage(Token));
                break;

            case "drive":
                StartDriving(rest.Length > 0 ? double.Parse(rest, CultureInfo.InvariantCulture) : 10);
                break;

            case "ping":
                await SendAsync(new PingMessage(Environment.TickCount64));
                break;

            case "echo":
                await SendAsync(new EchoMessage(rest));
                break;

            case "chat":
                await SendAsync(new ChatMessage(Token, RequireArgument(rest, "текст")));
                break;

            case "say":
                await SendAsync(new RoomChatMessage(Token, RequireArgument(rest, "текст")));
                break;

            case "bye":
                await SendAsync(new DisconnectMessage(rest.Length > 0 ? rest : "bye"));
                break;

            case "drop":
                CloseConnection(abort: true);
                Print(ConsoleColor.Yellow, "Соединение оборвано (RST).");
                break;

            case "raw":
                await SendRawPacketAsync(rest);
                break;

            case "bytes":
                var bytes = ParseHex(RequireArgument(rest, "hex"));
                await RequireConnection().SendRawAsync(bytes);
                PrintOutgoing($"{bytes.Length} сырых байт: {Convert.ToHexString(bytes)}");
                break;

            case "burst":
                await SendBurstAsync(rest);
                break;

            case "slow":
                await SendSlowAsync(rest);
                break;

            case "hex":
                var writer = new PayloadWriter();
                writer.WriteString(rest);
                Print(ConsoleColor.Gray, Convert.ToHexString(writer.WrittenSpan));
                break;

            case "autopong":
                _autoPong = ParseSwitch(rest);
                Print(ConsoleColor.Yellow, $"autopong: {OnOff(_autoPong)}");
                break;

            case "heartbeat":
                _showHeartbeat = ParseSwitch(rest);
                Print(ConsoleColor.Yellow, $"heartbeat: {OnOff(_showHeartbeat)}");
                break;

            case "quit" or "exit":
                return false;

            default:
                Print(ConsoleColor.Red, $"Неизвестная команда '{command}'. Введите help.");
                break;
        }

        return true;
    }

    private async Task ConnectAsync()
    {
        CloseConnection(abort: false);
        Print(ConsoleColor.Yellow, $"Подключение к {_host}:{_port}...");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var connection = await PacketConnection.ConnectAsync(_host, _port, timeout.Token);
            var receiveCts = new CancellationTokenSource();
            _connection = connection;
            _receiveCts = receiveCts;
            UpdatePrompt();
            _ = ReceiveLoopAsync(connection, receiveCts.Token);
            Print(ConsoleColor.Green, $"Подключено к {connection.RemoteEndPoint}. Теперь: register или login");
            await SendAsync(new HelloMessage(ProtocolConstants.Version));
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            Print(ConsoleColor.Red, $"Не удалось подключиться: {ex.Message}");
        }
    }

    private async Task QuitAsync()
    {
        if (_connection is { IsClosed: false } connection)
        {
            try
            {
                await connection.SendAsync(new DisconnectMessage("quit"));
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                // Соединение уже мёртво — просто закрываем.
            }
        }

        CloseConnection(abort: false);
    }

    private void CloseConnection(bool abort)
    {
        _receiveCts?.Cancel();
        _receiveCts?.Dispose();
        _receiveCts = null;

        var connection = Interlocked.Exchange(ref _connection, null);
        ForgetAccount();
        if (abort)
        {
            connection?.Abort();
        }
        else
        {
            connection?.Close();
        }
    }

    private async Task ReceiveLoopAsync(PacketConnection connection, CancellationToken token)
    {
        string reason;
        try
        {
            while (true)
            {
                var packet = await connection.ReceiveAsync(token);
                if (packet is null)
                {
                    reason = "сервер закрыл соединение";
                    break;
                }

                await OnPacketAsync(connection, packet.Value, token);
            }
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            return; // Мы сами закрыли соединение.
        }
        catch (ProtocolException ex)
        {
            reason = $"сервер нарушил протокол: {ex.Message}";
        }
        catch (SocketException ex)
        {
            reason = $"сетевая ошибка: {ex.SocketErrorCode}";
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        Print(ConsoleColor.Yellow, $"Соединение потеряно: {reason}. Для переподключения: connect");
        if (Interlocked.CompareExchange(ref _connection, null, connection) == connection)
        {
            ForgetAccount();
            connection.Close();
        }
    }

    private async Task OnPacketAsync(PacketConnection connection, Packet packet, CancellationToken token)
    {
        IMessage message;
        try
        {
            message = MessageSerializer.Deserialize(packet);
        }
        catch (ProtocolException ex)
        {
            PrintIncoming($"{packet} — не разобран ({ex.Message}), payload: {Convert.ToHexString(packet.Payload.Span)}");
            return;
        }

        switch (message)
        {
            case PingMessage ping:
                if (_showHeartbeat || !_autoPong)
                {
                    PrintIncoming($"Ping {ping.Timestamp}{(_autoPong ? " → Pong" : " (autopong off — не отвечаем)")}");
                }

                if (_autoPong)
                {
                    await connection.SendAsync(new PongMessage(ping.Timestamp), token);
                }

                break;

            case PongMessage pong:
                PrintIncoming($"Pong, RTT = {Environment.TickCount64 - pong.Timestamp} мс");
                break;

            case AuthSuccessMessage auth:
                _token = auth.Token;
                _login = auth.Login;
                UpdatePrompt();
                PrintIncoming(MessageFormatter.Format(message));
                break;

            case AckMessage { RequestType: PacketType.Logout }:
                ForgetAccount();
                PrintIncoming(MessageFormatter.Format(message));
                break;

            case RoomInviteMessage invite:
                Print(ConsoleColor.Magenta, $"← {MessageFormatter.Format(message)}  → принять: join {invite.RoomId}");
                break;

            case RaceSnapshotMessage snapshot:
                // снапшоты идут 30 раз в секунду — печатаем раз в секунду
                if (snapshot.Tick % Shared.Game.RaceRules.TickRate == 0)
                {
                    PrintIncoming(MessageFormatter.Format(message));
                }

                break;

            case ErrorMessage:
                Print(ConsoleColor.Red, $"← {MessageFormatter.Format(message)}");
                break;

            default:
                PrintIncoming(MessageFormatter.Format(message));
                break;
        }
    }

    /// <summary>
    /// «Газ в пол» на <paramref name="seconds"/> секунд: 30 раз в секунду шлёт ввод (газ, руль прямо), как настоящий клиент.
    /// Пакеты не печатаются, чтобы не засорять консоль; результат виден по снапшотам и итогам.
    /// </summary>
    private void StartDriving(double seconds)
    {
        var connection = RequireConnection();
        var token = Token;
        var throttle = new RaceInput(Throttle: true, Brake: false, Steer: 0).Pack();
        Print(ConsoleColor.Yellow, $"Газуем {seconds:0.#} с…");
        _ = Task.Run(async () =>
        {
            var until = DateTime.UtcNow.AddSeconds(seconds);
            try
            {
                while (DateTime.UtcNow < until)
                {
                    await connection.SendAsync(new PlayerInputMessage(token, Interlocked.Increment(ref _inputSeq), [throttle]));
                    await Task.Delay(TimeSpan.FromSeconds(RaceRules.TickSeconds));
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or System.Net.Sockets.SocketException)
            {
                // соединение закрыто — перестаём
            }
        });
    }

    private async Task SendAsync(IMessage message)
    {
        await RequireConnection().SendAsync(message);
        PrintOutgoing(MessageFormatter.Format(message));
    }

    private async Task SendRawPacketAsync(string args)
    {
        var (typeArg, hexArg) = SplitFirst(args);
        var type = ParsePacketType(RequireArgument(typeArg, "тип"));
        var payload = hexArg.Length > 0 ? ParseHex(hexArg) : [];
        await RequireConnection().SendAsync(new Packet(type, payload));
        PrintOutgoing($"raw {new Packet(type, payload)}: {Convert.ToHexString(payload)}");
    }

    private async Task SendBurstAsync(string args)
    {
        var (countArg, text) = SplitFirst(args);
        var count = int.Parse(RequireArgument(countArg, "n"), CultureInfo.InvariantCulture);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);

        // Все кадры склеены в один буфер и уходят одним вызовом Send.
        using var buffer = new MemoryStream();
        for (var i = 1; i <= count; i++)
        {
            buffer.Write(FrameEncoder.Encode(MessageSerializer.Serialize(new EchoMessage($"{text} #{i}"))));
        }

        await RequireConnection().SendRawAsync(buffer.ToArray());
        PrintOutgoing($"{count} × Echo одним Send ({buffer.Length} B)");
    }

    private async Task SendSlowAsync(string args)
    {
        var text = RequireArgument(args, "текст");
        var delayMs = 50;
        var (head, last) = SplitLast(text);
        if (head.Length > 0 && int.TryParse(last, CultureInfo.InvariantCulture, out var parsedDelay))
        {
            (text, delayMs) = (head, parsedDelay);
        }

        var connection = RequireConnection();
        var frame = FrameEncoder.Encode(MessageSerializer.Serialize(new EchoMessage(text)));
        PrintOutgoing($"Echo '{text}' по 1 байту ({frame.Length} B, пауза {delayMs} мс)...");
        for (var i = 0; i < frame.Length; i++)
        {
            await connection.SendRawAsync(frame.AsMemory(i, 1));
            await Task.Delay(delayMs);
        }
    }

    /// <summary>
    /// Токен для запросов. Если входа не было — пустая строка: сервер должен отклонить такую
    /// команду, это удобно проверять руками.
    /// </summary>
    private string Token => _token ?? string.Empty;

    private void ForgetAccount()
    {
        _token = null;
        _login = null;
        UpdatePrompt();
    }

    /// <summary><c>create &lt;название&gt; [2-4] [private]</c> — параметры разбираются с конца.</summary>
    private CreateRoomMessage ParseCreateRoom(string args)
    {
        var name = args;
        var isPrivate = false;
        byte maxPlayers = 2;
        var track = Track.Suburbs;

        var (head, last) = SplitLast(name);
        if (last.StartsWith("track:", StringComparison.OrdinalIgnoreCase)
            && byte.TryParse(last["track:".Length..], CultureInfo.InvariantCulture, out var trackNumber))
        {
            (name, track) = (head, (Track)trackNumber);
            (head, last) = SplitLast(name);
        }

        if (last.Equals("private", StringComparison.OrdinalIgnoreCase))
        {
            (name, isPrivate) = (head, true);
            (head, last) = SplitLast(name);
        }

        if (head.Length > 0 && byte.TryParse(last, CultureInfo.InvariantCulture, out var players))
        {
            (name, maxPlayers) = (head, players);
        }
        else if (byte.TryParse(name, CultureInfo.InvariantCulture, out players))
        {
            (name, maxPlayers) = (string.Empty, players);
        }

        return new CreateRoomMessage(Token, name, maxPlayers, isPrivate, track);
    }

    private PacketConnection RequireConnection() =>
        _connection is { IsClosed: false } connection
            ? connection
            : throw new InvalidOperationException("Нет подключения. Используйте connect.");

    private static PacketType ParsePacketType(string value)
    {
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return (PacketType)ushort.Parse(value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        if (ushort.TryParse(value, CultureInfo.InvariantCulture, out var number))
        {
            return (PacketType)number;
        }

        return Enum.TryParse<PacketType>(value, ignoreCase: true, out var type) && Enum.IsDefined(type)
            ? type
            : throw new FormatException($"Неизвестный тип пакета '{value}'.");
    }

    private static byte[] ParseHex(string value) =>
        Convert.FromHexString(string.Concat(value.Where(c => !char.IsWhiteSpace(c) && c != '-')));

    private static bool ParseSwitch(string value) => value.ToLowerInvariant() switch
    {
        "on" or "1" or "true" => true,
        "off" or "0" or "false" => false,
        _ => throw new FormatException("Ожидается on или off."),
    };

    private static string OnOff(bool value) => value ? "on" : "off";

    private static string RequireArgument(string value, string name) =>
        value.Length > 0 ? value : throw new ArgumentException($"Не указан аргумент: {name}.");

    private static (string Head, string Tail) SplitFirst(string value)
    {
        var index = value.IndexOf(' ', StringComparison.Ordinal);
        return index < 0 ? (value, string.Empty) : (value[..index], value[(index + 1)..].Trim());
    }

    private static (string Head, string Last) SplitLast(string value)
    {
        var index = value.LastIndexOf(' ');
        return index < 0 ? (value, string.Empty) : (value[..index].Trim(), value[(index + 1)..]);
    }

    private void PrintHelp() =>
        Print(ConsoleColor.Gray, $"{HelpText}\nСейчас: autopong {OnOff(_autoPong)}, heartbeat {OnOff(_showHeartbeat)}");

    private void PrintIncoming(string text) => Print(ConsoleColor.Cyan, $"← {text}");

    private void PrintOutgoing(string text) => Print(ConsoleColor.DarkGray, $"→ {text}");

    private void Print(ConsoleColor color, string text) =>
        _ui.WriteLine(color, $"[{DateTime.Now:HH:mm:ss}] {text}");

    /// <summary>Приглашение: <c>offline &gt;</c>, <c>127.0.0.1:7777 &gt;</c> или <c>Alice@127.0.0.1:7777 &gt;</c>.</summary>
    private void UpdatePrompt()
    {
        if (_connection is not { IsClosed: false })
        {
            _ui.SetPrompt(new("offline", ConsoleColor.Red), new(" > ", ConsoleColor.White));
            return;
        }

        var address = new ConsoleUi.PromptSegment($"{_host}:{_port}", ConsoleColor.Cyan);
        var arrow = new ConsoleUi.PromptSegment(" > ", ConsoleColor.White);
        if (_login is { } name)
        {
            _ui.SetPrompt(new(name, ConsoleColor.Green), new("@", ConsoleColor.DarkGray), address, arrow);
        }
        else
        {
            _ui.SetPrompt(address, arrow);
        }
    }
}

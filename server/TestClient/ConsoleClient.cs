using System.Globalization;
using System.Net.Sockets;
using RoadFighter.Shared.Framing;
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
        Команды:
          connect [host] [port]   подключиться (по умолчанию — к последнему адресу)
          hello <имя>             handshake (Hello)
          ping                    Ping серверу, в ответе будет RTT
          echo <текст>            Echo — сервер вернёт текст
          chat <текст>            сообщение в общий чат (видят все клиенты)
          bye [причина]           штатно выйти (Disconnect)
          drop                    оборвать соединение без Disconnect (RST)

        Отладка фрейминга:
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
        "connect", "hello", "ping", "echo", "chat", "bye", "drop", "raw", "bytes",
        "burst", "slow", "hex", "autopong", "heartbeat", "help", "quit",
    ];

    private readonly ConsoleUi _ui = new(Commands);
    private string _host = host;
    private int _port = port;
    private PacketConnection? _connection;
    private CancellationTokenSource? _receiveCts;
    private volatile bool _autoPong = true;
    private volatile bool _showHeartbeat;
    private volatile string? _pendingName;
    private volatile string? _playerName;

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
                _pendingName = RequireArgument(rest, "имя");
                await SendAsync(new HelloMessage(ProtocolConstants.Version, _pendingName));
                break;

            case "ping":
                await SendAsync(new PingMessage(Environment.TickCount64));
                break;

            case "echo":
                await SendAsync(new EchoMessage(rest));
                break;

            case "chat":
                await SendAsync(new ChatMessage(RequireArgument(rest, "текст")));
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
            Print(ConsoleColor.Green, $"Подключено к {connection.RemoteEndPoint}. Теперь: hello <имя>");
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
        _playerName = null;
        UpdatePrompt();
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
            _playerName = null;
            UpdatePrompt();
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

            case WelcomeMessage:
                _playerName = _pendingName;
                UpdatePrompt();
                PrintIncoming(message.ToString()!);
                break;

            default:
                PrintIncoming(message.ToString()!);
                break;
        }
    }

    private async Task SendAsync(IMessage message)
    {
        await RequireConnection().SendAsync(message);
        PrintOutgoing(message.ToString()!);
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
        if (_playerName is { } name)
        {
            _ui.SetPrompt(new(name, ConsoleColor.Green), new("@", ConsoleColor.DarkGray), address, arrow);
        }
        else
        {
            _ui.SetPrompt(address, arrow);
        }
    }
}

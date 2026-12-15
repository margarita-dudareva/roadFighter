using System.Net;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Server;

/// <summary>Настройки сервера. Привязываются к секции <c>Server</c> в appsettings.json.</summary>
public sealed class ServerOptions
{
    public const string SectionName = "Server";

    /// <summary>Адрес для Bind: <c>0.0.0.0</c> — все IPv4-интерфейсы, <c>::</c> — IPv4+IPv6.</summary>
    public string BindAddress { get; set; } = "0.0.0.0";

    /// <summary>TCP-порт. 0 — выбрать свободный автоматически (используется в тестах).</summary>
    public int Port { get; set; } = ProtocolConstants.DefaultPort;

    /// <summary>Длина очереди ожидающих Accept подключений.</summary>
    public int Backlog { get; set; } = 128;

    public int MaxClients { get; set; } = 64;

    /// <summary>Как часто сервер шлёт клиенту Ping.</summary>
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Сколько можно молчать (не присылать ни одного пакета), прежде чем клиент будет отключён.</summary>
    public TimeSpan ClientTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Сколько даётся на отправку Hello после подключения.</summary>
    public TimeSpan HandshakeTimeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Сколько ждать досылки исходящей очереди при отключении клиента.</summary>
    public TimeSpan DisconnectDrainTimeout { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Лимит исходящей очереди на клиента. Если клиент не успевает читать и очередь
    /// переполняется — он отключается, чтобы не тормозить остальных и не съесть память.
    /// </summary>
    public int SendQueueCapacity { get; set; } = 1024;

    /// <summary>Слушать UDP на том же порту: ввод и снапшоты заезда идут датаграммами, если UDP доходит.</summary>
    public bool UdpEnabled { get; set; } = true;

    /// <summary>Сколько UDP может молчать, прежде чем снапшоты снова пойдут по TCP.</summary>
    public TimeSpan UdpTimeout { get; set; } = TimeSpan.FromSeconds(3);

    public IPAddress ParseBindAddress() =>
        IPAddress.TryParse(BindAddress, out var address)
            ? address
            : throw new InvalidOperationException($"Некорректный {SectionName}:{nameof(BindAddress)}: '{BindAddress}'.");

    public void Validate()
    {
        _ = ParseBindAddress();
        Require(Port is >= 0 and <= IPEndPoint.MaxPort, nameof(Port));
        Require(Backlog > 0, nameof(Backlog));
        Require(MaxClients > 0, nameof(MaxClients));
        Require(HeartbeatInterval > TimeSpan.Zero, nameof(HeartbeatInterval));
        Require(ClientTimeout > HeartbeatInterval, nameof(ClientTimeout), "должен быть больше HeartbeatInterval");
        Require(HandshakeTimeout > TimeSpan.Zero, nameof(HandshakeTimeout));
        Require(DisconnectDrainTimeout > TimeSpan.Zero, nameof(DisconnectDrainTimeout));
        Require(SendQueueCapacity > 0, nameof(SendQueueCapacity));
    }

    private static void Require(bool condition, string name, string hint = "некорректное значение")
    {
        if (!condition)
        {
            throw new InvalidOperationException($"{SectionName}:{name} — {hint}.");
        }
    }
}

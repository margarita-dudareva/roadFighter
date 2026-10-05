namespace RoadFighter.Shared.Protocol;

/// <summary>Коды ошибок, которые сервер отправляет клиенту в пакете <see cref="PacketType.Error"/>.</summary>
public enum ErrorCode : ushort
{
    Unknown = 0,
    ProtocolViolation = 1,
    UnsupportedVersion = 2,
    NotAuthenticated = 3,
    AlreadyAuthenticated = 4,
    InvalidPlayerName = 5,
    ServerFull = 6,
    UnexpectedPacket = 7,
}

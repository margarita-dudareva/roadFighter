namespace RoadFighter.Shared.Protocol;

/// <summary>
/// Константы сетевого протокола. Формат кадра:
/// <code>[length: uint32 BE][type: uint16 BE][payload: length байт]</code>
/// Поле <c>length</c> содержит длину только payload (без заголовка).
/// </summary>
public static class ProtocolConstants
{
    /// <summary>Версия протокола. Увеличивать при любом несовместимом изменении формата.</summary>
    public const ushort Version = 12;

    public const int DefaultPort = 7777;

    public const int LengthFieldSize = sizeof(uint);
    public const int TypeFieldSize = sizeof(ushort);
    public const int HeaderSize = LengthFieldSize + TypeFieldSize;

    /// <summary>
    /// Максимальный размер payload. Защищает сервер от выделения гигантских буферов
    /// при получении мусорного или злонамеренного заголовка.
    /// </summary>
    public const int MaxPayloadSize = 64 * 1024;

    /// <summary>Максимальная длина строки в байтах UTF-8 (префикс длины — uint16).</summary>
    public const int MaxStringBytes = ushort.MaxValue;

    public const int MinLoginLength = 3;
    public const int MaxLoginLength = 32;
    public const int MinPasswordLength = 6;
    public const int MaxPasswordLength = 128;

    public const int MinPlayersPerRoom = 2;
    public const int MaxPlayersPerRoom = 4;
    public const int MaxRoomNameLength = 32;

    /// <summary>Максимальная длина сообщения чата комнаты в символах.</summary>
    public const int MaxChatLength = 200;
}

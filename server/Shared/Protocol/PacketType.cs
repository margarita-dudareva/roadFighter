namespace RoadFighter.Shared.Protocol;

/// <summary>
/// Тип пакета (2 байта в заголовке кадра). Значения сгруппированы по диапазонам,
/// чтобы новые игровые пакеты не пересекались со служебными.
/// </summary>
public enum PacketType : ushort
{
    // 0x00xx — соединение и сессия
    Hello = 0x0001,
    Welcome = 0x0002,
    Disconnect = 0x0003,
    Error = 0x0004,

    // 0x001x — heartbeat
    Ping = 0x0010,
    Pong = 0x0011,

    // 0x002x — отладка / чат
    Echo = 0x0020,
    Chat = 0x0021,
    ChatBroadcast = 0x0022,

    // 0x01xx и выше — зарезервировано под игровую логику (лобби, гонка и т.д.)
}

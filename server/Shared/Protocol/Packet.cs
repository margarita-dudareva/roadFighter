namespace RoadFighter.Shared.Protocol;

/// <summary>Один разобранный кадр протокола: тип + сырые байты payload.</summary>
public readonly record struct Packet(PacketType Type, ReadOnlyMemory<byte> Payload)
{
    public override string ToString() => $"{Type} (0x{(ushort)Type:X4}), {Payload.Length} B";
}

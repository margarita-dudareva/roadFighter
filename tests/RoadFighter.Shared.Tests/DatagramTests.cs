using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Networking;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Tests;

/// <summary>Формат UDP-датаграммы <c>[тип uint16 BE][payload]</c>: кодирование, разбор и отбраковка.</summary>
public sealed class DatagramTests
{
    [Fact]
    public void Encode_WritesTypeBigEndianThenPayload()
    {
        var bytes = Datagram.Encode(new Packet(PacketType.PlayerInput, new byte[] { 0xAA, 0xBB }));

        Assert.Equal(new byte[] { 0x01, 0x02, 0xAA, 0xBB }, bytes); // PlayerInput = 0x0102
    }

    [Fact]
    public void PlayerInput_SurvivesRoundTrip()
    {
        var input = new PlayerInputMessage("token", 42, [new RaceInput(true, false, -1).Pack(), new RaceInput(false, true, 1).Pack()]);

        var decoded = RoundTrip(input);

        var result = Assert.IsType<PlayerInputMessage>(decoded);
        Assert.Equal(input.Token, result.Token);
        Assert.Equal(input.FirstSeq, result.FirstSeq);
        Assert.Equal(input.Inputs, result.Inputs);
    }

    [Fact]
    public void RaceSnapshot_SurvivesRoundTrip()
    {
        var race = new RaceSimulation(TrackLayout.For(Track.Suburbs), 7);
        var me = race.AddPlayer(1, "alice", CarStats.Base);
        me.AddInputs(1, Enumerable.Repeat(new RaceInput(true, false, 0).Pack(), 60).ToArray());
        for (var i = 0; i < 60; i++)
            race.Step();
        var snapshot = new RaceSnapshotMessage(5, race.Tick, [new RacerSnapshotEntry(1, me.LastProcessedSeq, me.Racer.Capture())]);

        var result = Assert.IsType<RaceSnapshotMessage>(RoundTrip(snapshot));

        Assert.Equal(snapshot.Tick, result.Tick);
        var entry = Assert.Single(result.Racers);
        Assert.Equal(60, entry.LastInputSeq);
        Assert.Equal(me.Racer.Distance, entry.State.Distance);
        Assert.Equal(me.Racer.Speed, entry.State.Speed);
    }

    [Fact]
    public void UdpPackets_FitIntoOneDatagram()
    {
        var input = new PlayerInputMessage("token", 1, Enumerable.Repeat((byte)1, PlayerInputMessage.MaxInputs).ToArray());

        Assert.True(Datagram.Fits(MessageSerializer.Serialize(input)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TryDecode_RejectsDatagramShorterThanHeader(int length)
    {
        Assert.False(Datagram.TryDecode(new byte[length], out _));
    }

    [Fact]
    public void TryDecode_AcceptsHeaderWithoutPayload()
    {
        Assert.True(Datagram.TryDecode(new byte[] { 0x00, 0x10 }, out var packet));

        Assert.Equal(PacketType.Ping, packet.Type);
        Assert.Equal(0, packet.Payload.Length);
    }

    [Fact]
    public void TryDecode_RejectsDatagramOverLimit()
    {
        Assert.True(Datagram.TryDecode(new byte[Datagram.MaxSize], out _));
        Assert.False(Datagram.TryDecode(new byte[Datagram.MaxSize + 1], out _));
    }

    [Fact]
    public void Fits_IsFalseForPacketsOverLimit()
    {
        var payloadLimit = Datagram.MaxSize - ProtocolConstants.TypeFieldSize;

        Assert.True(Datagram.Fits(new Packet(PacketType.RaceSnapshot, new byte[payloadLimit])));
        Assert.False(Datagram.Fits(new Packet(PacketType.RaceSnapshot, new byte[payloadLimit + 1])));
    }

    [Fact]
    public void TruncatedPayload_IsRejectedByDeserializer()
    {
        var bytes = Datagram.Encode(MessageSerializer.Serialize(new UdpHelloMessage("token", true)));

        Assert.True(Datagram.TryDecode(bytes.AsMemory(0, bytes.Length - 3), out var packet));
        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    private static IMessage RoundTrip(IMessage message)
    {
        Assert.True(Datagram.TryDecode(Datagram.Encode(MessageSerializer.Serialize(message)), out var packet));
        return MessageSerializer.Deserialize(packet);
    }
}

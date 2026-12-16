using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Shared.Tests;

public class MessageSerializerTests
{
    private const string Token = "tok3n_value";

    private static readonly RoomInfo Room = new(5, "Трасса", RoomStatus.Racing, 2, 4, true, 11, Track.Beach);

    private static readonly IMessage[] Samples =
    [
        new HelloMessage(ProtocolConstants.Version),
        new WelcomeMessage(42, 5000),
        new DisconnectMessage("bye"),
        new ErrorMessage(ErrorCode.ServerFull, "Сервер заполнен"),
        new AckMessage(PacketType.Logout, "ok"),
        new PingMessage(long.MaxValue),
        new PongMessage(-1),
        new EchoMessage(""),
        new ChatMessage(Token, "Привет, мир! 🚗"),
        new ChatBroadcastMessage(7, "Bob", "gg"),

        new RegisterMessage("Игрок_1", "secret123"),
        new LoginMessage("alice", "p@ss"),
        new AuthSuccessMessage(Token, 1, "alice", 1_700_000_000_000),
        new LogoutMessage(Token),

        new GetProfileMessage(Token),
        new SelectSkinMessage(Token, 15),
        new SkinSelectionResultMessage(15, true, "Скин выбран."),
        new BuyUpgradeMessage(Token, UpgradeKind.Handling),
        new UpgradeResultMessage(UpgradeKind.MaxSpeed, false, 3, "Улучшение уже на максимальном уровне."),
        new ProfileMessage(
            1,
            "alice",
            500,
            1200,
            3,
            1,
            [new InventoryItemInfo(ItemType.Car, "classic", 1, true), new InventoryItemInfo(ItemType.Coins, "coins", 500, false)],
            [new AchievementInfo(AchievementCodes.FirstWin, 1_700_000_000_000)],
            [Track.Suburbs, Track.Beach]),
        new GetTopScoresMessage(Token, 10),
        new TopScoresMessage([new ScoreEntry(1, 2, "bob", 900, 1), new ScoreEntry(2, 1, "alice", 800, 2)]),
        new GetTrackRecordsMessage(Token),
        new TrackRecordsMessage([new TrackRecordEntry(Track.Forest, 2, "bob", 61_010, 5), new TrackRecordEntry(Track.Beach, 1, "alice", 59_990, 6)]),
        new AchievementUnlockedMessage(new AchievementInfo(AchievementCodes.FirstRace, 123)),

        new FindPlayerMessage(Token, "bob"),
        new PlayerFoundMessage(2, "bob", false, true),
        new GetOnlinePlayersMessage(Token),
        new OnlinePlayersMessage([new OnlinePlayerInfo(2, "bob", true), new OnlinePlayerInfo(3, "carol", false)]),
        new AddFriendMessage(Token, "bob"),
        new GetFriendRequestsMessage(Token),
        new FriendRequestListMessage([new FriendRequestInfo(2, "bob"), new FriendRequestInfo(3, "carol")]),
        new FriendRequestMessage(new FriendRequestInfo(2, "bob")),
        new RespondFriendRequestMessage(Token, 2, true),
        new RemoveFriendMessage(Token, "bob"),
        new GetFriendsMessage(Token),
        new FriendListMessage([new FriendInfo(2, "bob", true, 5), new FriendInfo(3, "carol", false, 0)]),
        new FriendUpdateMessage(new FriendInfo(2, "bob", false, 0)),
        new FriendRemovedMessage(2, "bob"),

        new ListRoomsMessage(Token),
        new RoomListMessage([Room, Room with { RoomId = 6, IsPrivate = false }]),
        new CreateRoomMessage(Token, "Трасса", 4, true, Track.Mountain),
        new QuickMatchMessage(Token, Track.Bridge),
        new SetRoomTrackMessage(Token, Track.Forest),
        new KickFromRoomMessage(Token, 12),
        new JoinRoomMessage(Token, 5),
        new LeaveRoomMessage(Token),
        new RoomStateMessage(Room, [new RoomPlayerInfo(11, "alice", true), new RoomPlayerInfo(12, "bob", false)]),
        new RoomLeftMessage(5, "вышел"),
        new QuickMatchMessage(Token),
        new CancelQuickMatchMessage(Token),
        new InviteToRoomMessage(Token, "bob"),
        new RoomInviteMessage(5, "Трасса", 11, "alice"),
        new RoomChatMessage(Token, "газуем! 🏁"),
        new UdpHelloMessage(Token, Confirmed: true),
        new UdpWelcomeMessage(),
        new RoomChatBroadcastMessage(5, 11, "alice", "газуем! 🏁"),

        new StartGameMessage(Token),
        new GameCountdownMessage(5, 3),
        new RaceStartedMessage(5, 180, -123456789, Track.Forest, 30, 30,
            [new RaceParticipantInfo(11, "alice", false, 360, 140, 110, 15), new RaceParticipantInfo(-1, "Бот", true, 331.2f, 140, 110)]),
        new RaceResultsMessage(5, [new RaceResultEntry(11, "alice", 1, 1500, true, 200, 61_010, 17, 42, BolideCaught: true), new RaceResultEntry(12, "bob", 2, 0, false, 0)]),
        new GetLiveRacesMessage(Token),
        new LiveRacesMessage([new LiveRaceInfo(5, Track.Beach, ["alice", "Бот"])]),
        new WatchRaceMessage(Token, 5),
        new StopWatchingRaceMessage(Token, 5),
        new RaceWatchStatusMessage(5, false, "Заезд прерван."),

        new PlayerInputMessage(Token, 41, [0, 1, 5, 9, 255]),
        new RaceSnapshotMessage(5, 120,
        [
            new RacerSnapshotEntry(11, 118, new RacerState(1234.5f, 300, 161.25f, -12.5f, 4, 0.3f, 0, 1.2f, 0, -1, 7, 2, 1, false,
                [121f, 226f], [true, false], [true, false, false, true, true, false, false, false, true, true], BolidePhase.Racing, 1180.5f)),
            new RacerSnapshotEntry(-1, 0, new RacerState(0, 0, 177, 0, 0, 0, 0, 0, 0, 0, -1, 0, 0, Finished: true, [], [], [])),
        ]),
        new RaceSnapshotMessage(9, 300, [], new WolfChaseState(160, 3200, 3320, 12, Caught: true)),
        new GetTrackTopMessage(Token, Track.Suburbs, 10),
        new TrackTopMessage(Track.Suburbs, [new TrackTopEntry(1, 2, "bob", 31_250, 5), new TrackTopEntry(2, 1, "alice", 33_010, 6)]),
    ];

    public static TheoryData<IMessage> AllMessages() => [.. Samples];

    [Theory]
    [MemberData(nameof(AllMessages))]
    public void RoundTrip_PreservesMessage(IMessage message)
    {
        var packet = MessageSerializer.Serialize(message);
        var restored = MessageSerializer.Deserialize(packet);

        Assert.Equal(message.Type, packet.Type);
        Assert.IsType(message.GetType(), restored);

        // Equivalent, а не Equal: в сообщениях со списками record сравнивает списки по ссылке.
        Assert.Equivalent(message, restored, strict: true);
    }

    [Fact]
    public void EveryPacketType_IsCoveredByRoundTripTest()
    {
        // Защита от ситуации «добавили тип в enum, но забыли сериализатор/тест».
        var covered = Samples.Select(m => m.Type).ToHashSet();

        Assert.Equal(Enum.GetValues<PacketType>().ToHashSet(), covered);
    }

    [Fact]
    public void Deserialize_UnknownType_Throws()
    {
        var packet = new Packet((PacketType)0xBEEF, Array.Empty<byte>());

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_TruncatedPayload_Throws()
    {
        var packet = new Packet(PacketType.Ping, new byte[] { 0, 0, 0 });

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_TrailingBytes_Throws()
    {
        var valid = MessageSerializer.Serialize(new PingMessage(1));
        var packet = new Packet(PacketType.Ping, (byte[])[.. valid.Payload.Span, 0xFF]);

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_StringLengthBeyondPayload_Throws()
    {
        // Префикс длины строки = 100, а байт всего 2.
        var packet = new Packet(PacketType.Echo, new byte[] { 0, 100, 0x41, 0x42 });

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void Deserialize_InvalidUtf8_Throws()
    {
        var packet = new Packet(PacketType.Echo, new byte[] { 0, 2, 0xC3, 0x28 });

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void List_WithCountLargerThanPayload_Throws()
    {
        // RoomList объявляет 1000 комнат, а данных нет.
        var packet = new Packet(PacketType.RoomList, new byte[] { 0x03, 0xE8 });

        Assert.Throws<ProtocolException>(() => MessageSerializer.Deserialize(packet));
    }

    [Fact]
    public void LoginAndRegister_DoNotExposePasswordInToString()
    {
        Assert.DoesNotContain("secret123", new RegisterMessage("alice", "secret123").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret123", new LoginMessage("alice", "secret123").ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(61_010, "1:01:01")]
    [InlineData(0, "0:00:00")]
    [InlineData(59_990, "0:59:99")]
    [InlineData(125_500, "2:05:50")]
    public void Tracks_FormatTime_ShowsMinutesSecondsHundredths(int milliseconds, string expected) =>
        Assert.Equal(expected, Tracks.FormatTime(milliseconds));
}

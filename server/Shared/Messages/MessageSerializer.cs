using RoadFighter.Shared.Protocol;
using RoadFighter.Shared.Serialization;

namespace RoadFighter.Shared.Messages;

/// <summary>
/// Преобразование типизированных сообщений в пакеты и обратно — середина протокола между сокетом и кодом игры.
/// <para>
/// Отправка: сообщение (например, <see cref="LoginMessage"/>) само записывает свои поля в <see cref="PayloadWriter"/>
/// в порядке, описанном в docs/messages.md; получается <see cref="Packet"/> = тип (2 байта) + payload.
/// Кадр «длина + тип + payload» вокруг него собирает уже <see cref="Framing.FrameEncoder"/>.
/// </para>
/// <para>
/// Приём: по типу пакета выбираем, какой класс читает payload. Неизвестный тип или лишние байты в конце —
/// <see cref="ProtocolException"/>: такой пакет не обрабатывается, а сервер отвечает ошибкой, а не падает.
/// </para>
/// </summary>
public static class MessageSerializer
{
    /// <summary>Сообщение → пакет: тип берётся из сообщения, поля пишутся по порядку в байты payload.</summary>
    public static Packet Serialize(IMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var writer = new PayloadWriter();
        message.Write(writer);
        return new Packet(message.Type, writer.ToArray());
    }

    /// <summary>
    /// Пакет → сообщение. Таблица ниже — единственное место, где код пакета (<see cref="PacketType"/>) связан
    /// с классом сообщения; тест ProtocolDocumentationTests сверяет эти коды с docs/messages.md.
    /// </summary>
    /// <exception cref="ProtocolException">Неизвестный тип пакета или некорректный payload.</exception>
    public static IMessage Deserialize(Packet packet)
    {
        // PayloadReader — ref struct поверх байтов пакета: читает поля по порядку без лишних копий
        var reader = new PayloadReader(packet.Payload.Span);
        IMessage message = packet.Type switch
        {
            PacketType.Hello => HelloMessage.Read(ref reader),
            PacketType.Welcome => WelcomeMessage.Read(ref reader),
            PacketType.Disconnect => DisconnectMessage.Read(ref reader),
            PacketType.Error => ErrorMessage.Read(ref reader),
            PacketType.Ack => AckMessage.Read(ref reader),

            PacketType.Ping => PingMessage.Read(ref reader),
            PacketType.Pong => PongMessage.Read(ref reader),

            PacketType.Echo => EchoMessage.Read(ref reader),
            PacketType.UdpHello => UdpHelloMessage.Read(ref reader),
            PacketType.UdpWelcome => UdpWelcomeMessage.Read(ref reader),
            PacketType.Chat => ChatMessage.Read(ref reader),
            PacketType.ChatBroadcast => ChatBroadcastMessage.Read(ref reader),

            PacketType.Register => RegisterMessage.Read(ref reader),
            PacketType.Login => LoginMessage.Read(ref reader),
            PacketType.AuthSuccess => AuthSuccessMessage.Read(ref reader),
            PacketType.Logout => LogoutMessage.Read(ref reader),

            PacketType.GetProfile => GetProfileMessage.Read(ref reader),
            PacketType.Profile => ProfileMessage.Read(ref reader),
            PacketType.SelectSkin => SelectSkinMessage.Read(ref reader),
            PacketType.SkinSelectionResult => SkinSelectionResultMessage.Read(ref reader),
            PacketType.GetTopScores => GetTopScoresMessage.Read(ref reader),
            PacketType.TopScores => TopScoresMessage.Read(ref reader),
            PacketType.AchievementUnlocked => AchievementUnlockedMessage.Read(ref reader),
            PacketType.GetTrackRecords => GetTrackRecordsMessage.Read(ref reader),
            PacketType.TrackRecords => TrackRecordsMessage.Read(ref reader),
            PacketType.GetOnlinePlayers => GetOnlinePlayersMessage.Read(ref reader),
            PacketType.OnlinePlayers => OnlinePlayersMessage.Read(ref reader),
            PacketType.FindPlayer => FindPlayerMessage.Read(ref reader),
            PacketType.PlayerFound => PlayerFoundMessage.Read(ref reader),
            PacketType.GetTrackTop => GetTrackTopMessage.Read(ref reader),
            PacketType.TrackTop => TrackTopMessage.Read(ref reader),

            PacketType.AddFriend => AddFriendMessage.Read(ref reader),
            PacketType.RemoveFriend => RemoveFriendMessage.Read(ref reader),
            PacketType.GetFriends => GetFriendsMessage.Read(ref reader),
            PacketType.FriendList => FriendListMessage.Read(ref reader),
            PacketType.FriendUpdate => FriendUpdateMessage.Read(ref reader),
            PacketType.FriendRemoved => FriendRemovedMessage.Read(ref reader),
            PacketType.GetFriendRequests => GetFriendRequestsMessage.Read(ref reader),
            PacketType.FriendRequestList => FriendRequestListMessage.Read(ref reader),
            PacketType.FriendRequest => FriendRequestMessage.Read(ref reader),
            PacketType.RespondFriendRequest => RespondFriendRequestMessage.Read(ref reader),

            PacketType.ListRooms => ListRoomsMessage.Read(ref reader),
            PacketType.RoomList => RoomListMessage.Read(ref reader),
            PacketType.CreateRoom => CreateRoomMessage.Read(ref reader),
            PacketType.JoinRoom => JoinRoomMessage.Read(ref reader),
            PacketType.LeaveRoom => LeaveRoomMessage.Read(ref reader),
            PacketType.RoomState => RoomStateMessage.Read(ref reader),
            PacketType.RoomLeft => RoomLeftMessage.Read(ref reader),
            PacketType.QuickMatch => QuickMatchMessage.Read(ref reader),
            PacketType.CancelQuickMatch => CancelQuickMatchMessage.Read(ref reader),
            PacketType.InviteToRoom => InviteToRoomMessage.Read(ref reader),
            PacketType.RoomInvite => RoomInviteMessage.Read(ref reader),
            PacketType.KickFromRoom => KickFromRoomMessage.Read(ref reader),
            PacketType.RoomChat => RoomChatMessage.Read(ref reader),
            PacketType.RoomChatBroadcast => RoomChatBroadcastMessage.Read(ref reader),
            PacketType.SetRoomTrack => SetRoomTrackMessage.Read(ref reader),

            PacketType.StartGame => StartGameMessage.Read(ref reader),
            PacketType.GameCountdown => GameCountdownMessage.Read(ref reader),
            PacketType.RaceStarted => RaceStartedMessage.Read(ref reader),
            PacketType.RaceResults => RaceResultsMessage.Read(ref reader),
            PacketType.GetLiveRaces => GetLiveRacesMessage.Read(ref reader),
            PacketType.LiveRaces => LiveRacesMessage.Read(ref reader),
            PacketType.WatchRace => WatchRaceMessage.Read(ref reader),
            PacketType.StopWatchingRace => StopWatchingRaceMessage.Read(ref reader),
            PacketType.RaceWatchStatus => RaceWatchStatusMessage.Read(ref reader),

            PacketType.BuyUpgrade => BuyUpgradeMessage.Read(ref reader),
            PacketType.UpgradeResult => UpgradeResultMessage.Read(ref reader),

            PacketType.PlayerInput => PlayerInputMessage.Read(ref reader),
            PacketType.RaceSnapshot => RaceSnapshotMessage.Read(ref reader),

            _ => throw new ProtocolException($"Неизвестный тип пакета 0x{(ushort)packet.Type:X4}."),
        };
        // все байты должны быть прочитаны: лишние значат, что клиент и сервер понимают формат по-разному
        reader.EnsureEnd();
        return message;
    }
}

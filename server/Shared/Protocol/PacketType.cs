namespace RoadFighter.Shared.Protocol;

/// <summary>
/// Тип пакета (2 байта в заголовке кадра). Значения сгруппированы по диапазонам,
/// чтобы новые игровые пакеты не пересекались со служебными.
/// </summary>
public enum PacketType : ushort
{
    // 0x000x — соединение и сессия
    Hello = 0x0001,
    Welcome = 0x0002,
    Disconnect = 0x0003,
    Error = 0x0004,
    Ack = 0x0005,

    // 0x001x — heartbeat
    Ping = 0x0010,
    Pong = 0x0011,

    // 0x002x — отладка / чат
    Echo = 0x0020,
    Chat = 0x0021,
    ChatBroadcast = 0x0022,

    // 0x003x — регистрация и вход
    Register = 0x0030,
    Login = 0x0031,
    AuthSuccess = 0x0032,
    Logout = 0x0033,

    // 0x004x — профиль, инвентарь, рекорды, достижения
    GetProfile = 0x0040,
    Profile = 0x0041,
    GetTopScores = 0x0042,
    TopScores = 0x0043,
    AchievementUnlocked = 0x0044,
    GetTrackRecords = 0x0045,
    TrackRecords = 0x0046,
    GetOnlinePlayers = 0x0047,
    OnlinePlayers = 0x0048,
    FindPlayer = 0x0049,
    PlayerFound = 0x004A,
    GetTrackTop = 0x004B,
    TrackTop = 0x004C,
    SelectSkin = 0x004D,
    SkinSelectionResult = 0x004E,

    // 0x005x — друзья
    AddFriend = 0x0050,
    RemoveFriend = 0x0051,
    GetFriends = 0x0052,
    FriendList = 0x0053,
    FriendUpdate = 0x0054,
    FriendRemoved = 0x0055,
    GetFriendRequests = 0x0056,
    FriendRequestList = 0x0057,
    FriendRequest = 0x0058,
    RespondFriendRequest = 0x0059,

    // 0x006x — лобби и комнаты
    ListRooms = 0x0060,
    RoomList = 0x0061,
    CreateRoom = 0x0062,
    JoinRoom = 0x0063,
    LeaveRoom = 0x0064,
    RoomState = 0x0065,
    RoomLeft = 0x0066,
    QuickMatch = 0x0067,
    CancelQuickMatch = 0x0068,
    InviteToRoom = 0x0069,
    RoomInvite = 0x006A,
    KickFromRoom = 0x006B,
    RoomChat = 0x006C,
    RoomChatBroadcast = 0x006D,
    SetRoomTrack = 0x006E,

    // 0x007x — игра в комнате
    StartGame = 0x0070,
    GameCountdown = 0x0071,
    RaceStarted = 0x0072,
    // 0x0073 (FinishRace) с v6 не используется: финиш определяет сервер
    RaceResults = 0x0074,
    GetLiveRaces = 0x0075,
    LiveRaces = 0x0076,
    WatchRace = 0x0077,
    StopWatchingRace = 0x0078,
    RaceWatchStatus = 0x0079,

    // 0x008x — магазин улучшений
    BuyUpgrade = 0x0080,
    UpgradeResult = 0x0081,

    // 0x01xx — игровой процесс. 0x0100 и 0x0101 (PlayerState / OpponentState) с v6 не используются:
    // клиент шлёт только ввод, а состояние машин считает и рассылает сервер.
    PlayerInput = 0x0102,
    RaceSnapshot = 0x0103,
    // по UDP: привязка UDP-адреса к сессии (с v12)
    UdpHello = 0x0104,
    UdpWelcome = 0x0105,
}

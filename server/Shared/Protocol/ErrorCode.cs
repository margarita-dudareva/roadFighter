namespace RoadFighter.Shared.Protocol;

/// <summary>Коды ошибок, которые сервер отправляет клиенту в пакете <see cref="PacketType.Error"/>.</summary>
public enum ErrorCode : ushort
{
    Unknown = 0,

    // Протокол и соединение
    ProtocolViolation = 1,
    UnsupportedVersion = 2,
    NotAuthenticated = 3,
    AlreadyAuthenticated = 4,
    InvalidLogin = 5,
    ServerFull = 6,
    UnexpectedPacket = 7,
    HandshakeRequired = 8,

    // Авторизация
    InvalidToken = 10,
    InvalidCredentials = 11,
    LoginTaken = 12,
    WeakPassword = 13,
    TooManyAttempts = 14,

    // Друзья
    UserNotFound = 20,
    AlreadyFriends = 21,
    NotFriends = 22,
    FriendOffline = 23,
    CannotAddSelf = 24,
    FriendRequestAlreadySent = 25,
    FriendRequestNotFound = 26,

    // Лобби и комнаты
    RoomNotFound = 30,
    RoomFull = 31,
    AlreadyInRoom = 32,
    NotInRoom = 33,
    NotRoomHost = 34,
    InvalidRoomState = 35,
    NotEnoughPlayers = 36,
    RoomAccessDenied = 37,
    AlreadySearching = 38,
    InvalidRoomSettings = 39,

    // Чат
    InvalidChatMessage = 40,
    ChatSpam = 41,

    // Прогресс
    TrackLocked = 50,
}




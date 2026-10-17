using Avalonia.Threading;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Связывает экраны лобби с сервером: запрашивает рекорды трасс, друзей и игроков онлайн,
/// раскладывает ответы по колонкам и отправляет действия игрока (поиск, добавить в друзья, в команду).
/// </summary>
public sealed class LobbyPresenter
{
    private static readonly TimeSpan OnlineRefreshInterval = TimeSpan.FromSeconds(5);

    private enum Request { None, Search, AddFriend, Team }

    private readonly ServerConnection _server;
    private readonly RatingPanel _rating;
    private readonly FriendsView _friendsView;
    private readonly Dictionary<long, FriendInfo> _friends = [];
    private readonly HashSet<string> _pendingAdds = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly DispatcherTimer _onlineTimer;
    private Request _lastRequest;
    private string? _lastSearchLogin;
    private string? _teamInviteTarget;
    private int _roomId;

    public LobbyPresenter(ServerConnection server, RatingPanel rating, FriendsView friendsView)
    {
        _server = server;
        _rating = rating;
        _friendsView = friendsView;

        _server.MessageReceived += OnMessage;
        _friendsView.SearchRequested += OnSearchRequested;
        _friendsView.AddFriendRequested += OnAddFriendRequested;
        _friendsView.AddToTeamRequested += OnAddToTeamRequested;

        _onlineTimer = new DispatcherTimer { Interval = OnlineRefreshInterval };
        _onlineTimer.Tick += (_, _) => Send(new GetOnlinePlayersMessage(_server.Token));
    }

    /// <summary>Вход выполнен: загружаем всё, что показывает лобби.</summary>
    public void Start()
    {
        _friends.Clear();
        _roomId = 0;
        RefreshLobby();
    }

    /// <summary>Вышли или потеряли соединение: сбрасываем состояние.</summary>
    public void Stop()
    {
        _onlineTimer.Stop();
        _friends.Clear();
        _pendingAdds.Clear();
        _roomId = 0;
        _teamInviteTarget = null;
    }

    /// <summary>Показан главный экран лобби: обновляем рейтинг трасс.</summary>
    public void RefreshLobby()
    {
        Send(new GetTrackRecordsMessage(_server.Token));
        Send(new GetFriendsMessage(_server.Token));
    }

    /// <summary>Открыта/закрыта вкладка «Друзья»: пока она открыта, список игроков онлайн обновляется сам.</summary>
    public void SetFriendsTabOpen(bool open)
    {
        if (!open)
        {
            _onlineTimer.Stop();
            return;
        }

        Send(new GetFriendsMessage(_server.Token));
        Send(new GetOnlinePlayersMessage(_server.Token));
        _onlineTimer.Start();
    }

    private void OnSearchRequested(string query)
    {
        _lastRequest = Request.Search;
        _lastSearchLogin = null;
        Send(new FindPlayerMessage(_server.Token, query));
    }

    private void OnAddFriendRequested(string login)
    {
        _lastRequest = Request.AddFriend;
        _pendingAdds.Add(login);
        Send(new AddFriendMessage(_server.Token, login));
    }

    /// <summary>«Команда» — своя комната: если её ещё нет, создаём закрытую и зовём в неё друга.</summary>
    private void OnAddToTeamRequested(string login)
    {
        _lastRequest = Request.Team;
        if (_roomId != 0)
        {
            Send(new InviteToRoomMessage(_server.Token, login));
            return;
        }

        _teamInviteTarget = login;
        Send(new CreateRoomMessage(_server.Token, "Команда", ProtocolConstants.MaxPlayersPerRoom, IsPrivate: true));
    }

    private void OnMessage(IMessage message)
    {
        switch (message)
        {
            case TrackRecordsMessage records:
                _rating.SetRecords(records.Records);
                break;

            case FriendListMessage list:
                _friends.Clear();
                foreach (var friend in list.Friends)
                    _friends[friend.UserId] = friend;
                ShowFriends();
                break;

            case FriendUpdateMessage update:
                OnFriendUpdate(update.Friend);
                break;

            case FriendRemovedMessage removed:
                _friends.Remove(removed.UserId);
                ShowFriends();
                Send(new GetOnlinePlayersMessage(_server.Token));
                break;

            case OnlinePlayersMessage online:
                _friendsView.SetOnlinePlayers(online.Players);
                break;

            case PlayerFoundMessage found:
                _lastSearchLogin = found.Login;
                _friendsView.ShowSearchResult(found);
                break;

            case RoomStateMessage state:
                _roomId = state.Room.RoomId;
                if (_teamInviteTarget is { } target)
                {
                    _teamInviteTarget = null;
                    Send(new InviteToRoomMessage(_server.Token, target));
                }

                break;

            case RoomLeftMessage:
                _roomId = 0;
                break;

            case AckMessage ack when ack.RequestType == PacketType.InviteToRoom:
                _friendsView.ShowNotice(ack.Message);
                break;

            case ErrorMessage error:
                OnError(error);
                break;
        }
    }

    private void OnFriendUpdate(FriendInfo friend)
    {
        var isNew = !_friends.ContainsKey(friend.UserId);
        _friends[friend.UserId] = friend;
        ShowFriends();

        if (isNew)
        {
            // Игрок стал другом: у него пропадает кнопка «добавить в друзья» в поиске и среди онлайн.
            if (_pendingAdds.Remove(friend.Login))
                _friendsView.ShowNotice($"{friend.Login} добавлен в друзья.");

            Send(new GetOnlinePlayersMessage(_server.Token));
            if (string.Equals(_lastSearchLogin, friend.Login, StringComparison.CurrentCultureIgnoreCase))
                _friendsView.ShowSearchResult(new PlayerFoundMessage(friend.UserId, friend.Login, IsFriend: true, friend.IsOnline));
        }
    }

    private void OnError(ErrorMessage error)
    {
        switch (_lastRequest)
        {
            case Request.Search:
                _friendsView.ShowSearchMessage(error.Code == ErrorCode.UserNotFound ? "Игрок не найден." : error.Message);
                break;
            case Request.AddFriend:
                _pendingAdds.Clear();
                _friendsView.ShowNotice(error.Message);
                break;
            case Request.Team:
                _teamInviteTarget = null;
                _friendsView.ShowNotice(error.Message);
                break;
        }

        _lastRequest = Request.None;
    }

    private void ShowFriends() =>
        _friendsView.SetFriends(_friends.Values
            .OrderByDescending(f => f.IsOnline)
            .ThenBy(f => f.Login, StringComparer.CurrentCultureIgnoreCase));

    private async void Send(IMessage message)
    {
        try
        {
            await _server.SendAsync(message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            _friendsView.ShowNotice("Нет соединения с сервером.");
        }
    }
}

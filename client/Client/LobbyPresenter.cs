using Avalonia.Threading;
using RoadFighter.Client.Game;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Связывает экраны лобби с сервером: запрашивает рекорды трасс, друзей и игроков онлайн,
/// раскладывает ответы по колонкам и отправляет действия игрока (поиск, добавить в друзья, в команду).
/// </summary>
/// <summary>Напарник по комнате: кто он, хозяин ли он, и хозяин ли мы.</summary>
public sealed record TeammateInfo(long UserId, string Login, bool TeammateIsHost, bool IAmHost);

public sealed class LobbyPresenter
{
    /// <summary>В команде — игрок и один напарник.</summary>
    private const int TeamSize = 2;

    private static readonly TimeSpan OnlineRefreshInterval = TimeSpan.FromSeconds(5);

    private enum Request { None, Search, AddFriend, Team, Respond, Join, Kick, Play, SelectTrack }

    private readonly ServerConnection _server;
    private readonly RatingPanel _rating;
    private readonly FriendsView _friendsView;
    private readonly LobbyFriendsPanel _lobbyFriends;
    private readonly OnlineFriendsPopup _popup;
    private readonly GameInvitePopup _invitePopup;
    private readonly MessagePopup _warningPopup;
    private TeammateInfo? _teammate;
    private readonly Queue<RoomInviteMessage> _invites = new();
    private RoomInviteMessage? _currentInvite;
    private int _joinAfterLeave;
    private HashSet<string> _roomMembers = [];
    private readonly Dictionary<long, FriendInfo> _friends = [];
    private readonly Dictionary<long, FriendRequestInfo> _requests = [];
    private readonly HashSet<string> _pendingAdds = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly DispatcherTimer _onlineTimer;
    private readonly DispatcherTimer _profileRefreshTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private Request _lastRequest;
    private string? _lastSearchLogin;
    private string? _teamInviteTarget;
    private RoomInfo? _room;
    private bool _searching;
    private byte? _skinRequest;
    private UpgradeKind? _upgradeRequest;
    private Track _preferredTrack = Track.Suburbs;

    public Track SelectedTrack => _room?.Track ?? _preferredTrack;

    /// <summary>Трассы, пройденные до финиша (из профиля): по ним окно выбора трассы показывает замок «Сельской местности».</summary>
    public IReadOnlyList<Track> FinishedTracks { get; private set; } = [];
    public bool CanSelectTrack => !_searching && (_room is null
        || (_room.Status == RoomStatus.Waiting && _room.HostUserId == _server.Session?.UserId));
    public event Action? TrackSelectionChanged;
    public event Action<ProfileMessage?>? ProfileChanged;
    public event Action<AchievementInfo>? AchievementUnlocked;
    public event Action<SkinSelectionResultMessage>? SkinSelectionCompleted;

    /// <summary>Напарник по комнате изменился: первый другой игрок в комнате или <c>null</c>, если мы одни.</summary>
    public event Action<TeammateInfo?>? TeammateChanged;

    /// <summary>Начался или закончился быстрый поиск соперника.</summary>
    public event Action<bool>? SearchingChanged;

    public void SelectTrack(Track track)
    {
        if (!CanSelectTrack || !TrackProfiles.IsAvailable(track))
            return;

        _preferredTrack = track;
        if (_room is not null && _room.Track != track)
        {
            _lastRequest = Request.SelectTrack;
            Send(new SetRoomTrackMessage(_server.Token, track));
        }
        else
        {
            TrackSelectionChanged?.Invoke();
        }
    }

    /// <summary>
    /// «Играть». С напарником гонку запускает хозяин команды. Одному — быстрый поиск случайного соперника
    /// (если игрок один в своей комнате, сначала выходим из неё); повторное нажатие отменяет поиск.
    /// </summary>
    public void Play()
    {
        _lastRequest = Request.Play;
        if (_searching)
        {
            Send(new CancelQuickMatchMessage(_server.Token));
            return;
        }

        if (_teammate is { } teammate)
        {
            if (teammate.IAmHost)
                Send(new StartGameMessage(_server.Token));
            else
            {
                _lastRequest = Request.None;
                Notify($"Гонку запускает хозяин команды — {teammate.Login}.");
            }
            return;
        }

        if (_room is not null)
            Send(new LeaveRoomMessage(_server.Token));
        Send(new QuickMatchMessage(_server.Token, SelectedTrack));
    }

    private void SetSearching(bool searching)
    {
        if (_searching == searching)
            return;
        _searching = searching;
        SearchingChanged?.Invoke(searching);
        TrackSelectionChanged?.Invoke();
    }

    /// <summary>«×» рядом с напарником: хозяин удаляет его из команды, а приглашённый выходит из команды сам.</summary>
    public void RemoveTeammate(TeammateInfo teammate)
    {
        if (teammate.IAmHost)
        {
            _lastRequest = Request.Kick;
            Send(new KickFromRoomMessage(_server.Token, teammate.UserId));
        }
        else
        {
            _lastRequest = Request.Kick;
            Send(new LeaveRoomMessage(_server.Token));
        }
    }

    private void SetTeammate(TeammateInfo? teammate)
    {
        _teammate = teammate;
        TeammateChanged?.Invoke(teammate);
    }

    public LobbyPresenter(ServerConnection server, RatingPanel rating, FriendsView friendsView, LobbyFriendsPanel lobbyFriends, OnlineFriendsPopup popup, GameInvitePopup invitePopup, MessagePopup warningPopup)
    {
        _warningPopup = warningPopup;
        _invitePopup = invitePopup;
        _popup = popup;
        _lobbyFriends = lobbyFriends;
        _server = server;
        _rating = rating;
        _friendsView = friendsView;

        _server.MessageReceived += OnMessage;
        _friendsView.SearchRequested += OnSearchRequested;
        _friendsView.AddFriendRequested += OnAddFriendRequested;
        _friendsView.AddToTeamRequested += OnAddToTeamRequested;
        _friendsView.RequestAnswered += OnRequestAnswered;
        _lobbyFriends.InviteRequested += OnAddToTeamRequested;
        _invitePopup.Answered += OnInviteAnswered;
        _popup.InviteRequested += login =>
        {
            _popup.IsVisible = false;
            OnAddToTeamRequested(login);
        };

        _onlineTimer = new DispatcherTimer { Interval = OnlineRefreshInterval };
        _onlineTimer.Tick += (_, _) => RefreshOnlineLists();
        _profileRefreshTimer.Tick += (_, _) => RefreshProfile();
    }

    /// <summary>Вход выполнен: загружаем всё, что показывает лобби.</summary>
    public void Start()
    {
        ProfileChanged?.Invoke(null);
        _friends.Clear();
        _requests.Clear();
        _room = null;
        TrackSelectionChanged?.Invoke();
        RefreshLobby();
    }

    /// <summary>Вышли или потеряли соединение: сбрасываем состояние.</summary>
    public void Stop()
    {
        _skinRequest = null;
        ProfileChanged?.Invoke(null);
        _onlineTimer.Stop();
        _profileRefreshTimer.Stop();
        _friendsView.SetOnlineRaces([]);
        _friends.Clear();
        _lobbyFriends.SetFriends([]);
        _popup.SetFriends([]);
        _popup.IsVisible = false;
        _invites.Clear();
        _currentInvite = null;
        _joinAfterLeave = 0;
        _roomMembers = [];
        SetTeammate(null);
        _invitePopup.IsVisible = false;
        _requests.Clear();
        _friendsView.SetRequests([]);
        _pendingAdds.Clear();
        _room = null;
        _teamInviteTarget = null;
        SetSearching(false);
        TrackSelectionChanged?.Invoke();
    }

    /// <summary>Обновляем баланс игрока, рейтинг трасс и данные о друзьях.</summary>
    public void RefreshLobby()
    {
        RefreshProfile();
        Send(new GetTrackRecordsMessage(_server.Token));
        Send(new GetFriendsMessage(_server.Token));
        Send(new GetFriendRequestsMessage(_server.Token));
    }

    private void RefreshProfile()
    {
        _profileRefreshTimer.Stop();
        Send(new GetProfileMessage(_server.Token));
    }

    public void SelectSkin(byte number)
    {
        _skinRequest = number;
        Send(new SelectSkinMessage(_server.Token, number),
            error => CompleteSkinSelection(new SkinSelectionResultMessage(number, false, error)));
    }

    /// <summary>Итог покупки улучшения (ответ сервера или ошибка отправки).</summary>
    public event Action<UpgradeResultMessage>? UpgradeCompleted;

    public void BuyUpgrade(UpgradeKind kind)
    {
        _upgradeRequest = kind;
        Send(new BuyUpgradeMessage(_server.Token, kind),
            error => CompleteUpgrade(new UpgradeResultMessage(kind, false, 0, error)));
    }

    private void CompleteUpgrade(UpgradeResultMessage result)
    {
        if (_upgradeRequest != result.Kind)
            return;

        _upgradeRequest = null;
        UpgradeCompleted?.Invoke(result);
    }

    private void CompleteSkinSelection(SkinSelectionResultMessage result)
    {
        if (_skinRequest != result.SkinNumber)
            return;

        _skinRequest = null;
        SkinSelectionCompleted?.Invoke(result);
    }

    /// <summary>Пришёл топ-10 трассы (ответ на <see cref="RequestTrackTop"/>).</summary>
    public event Action<TrackTopMessage>? TrackTopReceived;

    /// <summary>Запросить у сервера топ-10 трассы по времени.</summary>
    public void RequestTrackTop(Track track) => Send(new GetTrackTopMessage(_server.Token, track, TrackTopPopup.TopSize));

    /// <summary>Пока открыта вкладка «Друзья», списки игроков и заездов обновляются автоматически.</summary>
    public void SetFriendsTabOpen(bool open)
    {
        if (!open)
        {
            _onlineTimer.Stop();
            return;
        }

        Send(new GetFriendsMessage(_server.Token));
        Send(new GetFriendRequestsMessage(_server.Token));
        RefreshOnlineLists();
        _onlineTimer.Start();
    }

    public void RefreshOnlineLists()
    {
        Send(new GetOnlinePlayersMessage(_server.Token));
        Send(new GetLiveRacesMessage(_server.Token));
    }

    private void OnRequestAnswered(FriendRequestInfo request, bool accept)
    {
        _lastRequest = Request.Respond;
        _requests.Remove(request.FromUserId);
        ShowRequests();
        if (accept)
            _pendingAdds.Add(request.FromLogin); // когда придёт FriendUpdate, покажем «добавлен в друзья»

        Send(new RespondFriendRequestMessage(_server.Token, request.FromUserId, accept));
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
        if (_teammate is { } current)
        {
            // В команде только двое: чтобы позвать другого, нужно сначала убрать текущего напарника.
            _popup.IsVisible = false;
            _warningPopup.Show(current.IAmHost
                ? $"У вас уже есть напарник — {current.Login}. Чтобы играть с другим игроком, сначала удалите {current.Login} из команды (кнопка × рядом с его ником)."
                : $"Вы в команде с {current.Login}. Чтобы играть с другим игроком, сначала выйдите из команды (кнопка × рядом с ником {current.Login}).");
            return;
        }

        _lastRequest = Request.Team;
        if (_room is not null)
        {
            Send(new InviteToRoomMessage(_server.Token, login));
            return;
        }

        _teamInviteTarget = login;
        Send(new CreateRoomMessage(_server.Token, "Команда", TeamSize, IsPrivate: true, Track: SelectedTrack));
    }

    private void OnMessage(IMessage message)
    {
        switch (message)
        {
            case ProfileMessage profile when profile.UserId == _server.Session?.UserId:
                FinishedTracks = profile.FinishedTracks;
                ProfileChanged?.Invoke(profile);
                break;

            case AchievementUnlockedMessage unlocked when _server.Session is not null:
                AchievementUnlocked?.Invoke(unlocked.Achievement);
                _profileRefreshTimer.Start();
                break;

            case SkinSelectionResultMessage selection:
                CompleteSkinSelection(selection);
                break;

            case UpgradeResultMessage upgrade:
                CompleteUpgrade(upgrade);
                break;

            case ErrorMessage error when _upgradeRequest is { } kind
                && error.Code is ErrorCode.InvalidToken or ErrorCode.NotAuthenticated:
                CompleteUpgrade(new UpgradeResultMessage(kind, false, 0, error.Message));
                break;

            case ErrorMessage error when _skinRequest is { } number
                && error.Code is ErrorCode.InvalidToken or ErrorCode.NotAuthenticated:
                CompleteSkinSelection(new SkinSelectionResultMessage(number, false, error.Message));
                break;

            case TrackTopMessage top:
                TrackTopReceived?.Invoke(top);
                break;

            case TrackRecordsMessage records:
                _rating.SetRecords(records.Records);
                break;

            case FriendRequestListMessage requests:
                _requests.Clear();
                foreach (var request in requests.Requests)
                    _requests[request.FromUserId] = request;
                ShowRequests();
                break;

            case FriendRequestMessage incoming:
                _requests[incoming.Request.FromUserId] = incoming.Request;
                ShowRequests();
                Notify($"{incoming.Request.FromLogin} хочет с вами дружить.");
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

            case LiveRacesMessage live:
                _friendsView.SetOnlineRaces(live.Races);
                break;

            case PlayerFoundMessage found:
                _lastSearchLogin = found.Login;
                _lastRequest = Request.None;
                _friendsView.ShowSearchResult(found);
                break;

            case RoomInviteMessage invite:
                if (_currentInvite?.RoomId != invite.RoomId && !_invites.Any(i => i.RoomId == invite.RoomId))
                    _invites.Enqueue(invite);
                ShowNextInvite();
                break;

            case RoomStateMessage state:
                _room = state.Room;
                SetSearching(false); // быстрый поиск нашёл соперника — мы уже в комнате
                TrackSelectionChanged?.Invoke();
                if (_lastRequest == Request.SelectTrack && state.Room.Track == _preferredTrack)
                    _lastRequest = Request.None;
                AnnounceRoomChanges(state);
                var me = state.Players.FirstOrDefault(p => string.Equals(p.Login, _server.Session?.Login, StringComparison.CurrentCultureIgnoreCase));
                var other = state.Players.FirstOrDefault(p => p != me);
                SetTeammate(other is null ? null : new TeammateInfo(other.UserId, other.Login, other.IsHost, me?.IsHost ?? false));
                if (_teamInviteTarget is { } target)
                {
                    _teamInviteTarget = null;
                    Send(new InviteToRoomMessage(_server.Token, target));
                }

                break;

            case RoomLeftMessage left:
                if (left.Reason.Contains("удалил", StringComparison.Ordinal))
                    Notify("Хозяин удалил вас из команды.");
                else if (_joinAfterLeave == 0 && _lastRequest == Request.Kick)
                {
                    Notify("Вы вышли из команды.");
                    _lastRequest = Request.None;
                }

                _room = null;
                TrackSelectionChanged?.Invoke();
                _roomMembers = [];
                SetTeammate(null);
                if (_joinAfterLeave != 0)
                {
                    // Принимаем приглашение: сначала вышли из своей комнаты, теперь входим в чужую.
                    var roomId = _joinAfterLeave;
                    _joinAfterLeave = 0;
                    _lastRequest = Request.Join;
                    Send(new JoinRoomMessage(_server.Token, roomId));
                }

                break;

            case AckMessage ack when ack.RequestType == PacketType.KickFromRoom:
                _lastRequest = Request.None;
                Notify(ack.Message);
                break;

            case AckMessage ack when ack.RequestType is PacketType.AddFriend or PacketType.RespondFriendRequest:
                _pendingAdds.Clear();
                _lastRequest = Request.None;
                Notify(ack.Message);
                break;

            case AckMessage ack when ack.RequestType == PacketType.InviteToRoom:
                Notify(ack.Message);
                break;

            case AckMessage ack when ack.RequestType == PacketType.QuickMatch:
                _lastRequest = Request.None;
                SetSearching(true);
                Notify("Ищем соперника… Если никого не найдём за 10 секунд — поедете с компьютером. «Отмена» — прекратить поиск.");
                break;

            case AckMessage ack when ack.RequestType == PacketType.CancelQuickMatch:
                _lastRequest = Request.None;
                SetSearching(false);
                Notify(ack.Message);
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
                Notify($"{friend.Login} добавлен в друзья.");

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
                Notify(error.Message);
                break;
            case Request.Team:
                _teamInviteTarget = null;
                Notify(error.Message);
                break;
            case Request.Kick:
                Notify(error.Message);
                break;
            case Request.Join:
            case Request.SelectTrack:
                Notify(error.Message); // например, комната уже закрыта или заполнена
                break;
            case Request.Play:
                if (error.Code == ErrorCode.InvalidRoomState)
                    SetSearching(false); // отменяли поиск, а соперник уже нашёлся
                Notify(error.Message);
                break;
            case Request.Respond:
                _pendingAdds.Clear();
                Notify(error.Message);
                Send(new GetFriendRequestsMessage(_server.Token)); // список заявок мог устареть
                break;
        }

        _lastRequest = Request.None;
    }

    /// <summary>Сообщение показывается и на вкладке «Друзья», и на главном экране — смотря где игрок.</summary>
    private void Notify(string text)
    {
        _friendsView.ShowNotice(text);
        _lobbyFriends.ShowNotice(text);
    }

    /// <summary>Показывает следующее приглашение, если окно сейчас свободно.</summary>
    private void ShowNextInvite()
    {
        if (_currentInvite is not null || !_invites.TryDequeue(out var next))
            return;

        _currentInvite = next;
        _invitePopup.Show(next.FromLogin);
    }

    private void OnInviteAnswered(bool accept)
    {
        var invite = _currentInvite;
        _currentInvite = null;
        _invitePopup.IsVisible = false;

        if (accept && invite is not null)
        {
            if (_room is not null)
            {
                _joinAfterLeave = invite.RoomId;
                _lastRequest = Request.Join;
                Send(new LeaveRoomMessage(_server.Token));
            }
            else
            {
                _lastRequest = Request.Join;
                Send(new JoinRoomMessage(_server.Token, invite.RoomId));
            }
        }

        ShowNextInvite();
    }

    /// <summary>Сообщение, когда кто-то вошёл в нашу комнату (или мы вошли в чужую).</summary>
    private void AnnounceRoomChanges(RoomStateMessage state)
    {
        var members = state.Players.Select(p => p.Login).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var me = _server.Session?.Login;

        if (_roomMembers.Count == 0)
        {
            if (members.Count > 1)
                Notify($"Вы в команде: {string.Join(", ", members.Where(m => !string.Equals(m, me, StringComparison.CurrentCultureIgnoreCase)))}.");
        }
        else
        {
            var joined = members.Except(_roomMembers, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (joined.Count > 0)
                Notify($"{string.Join(", ", joined)} присоединился к команде.");
        }

        _roomMembers = members;
    }

    private void ShowRequests() => _friendsView.SetRequests(_requests.Values);

    private void ShowFriends()
    {
        var sorted = _friends.Values
            .OrderByDescending(f => f.IsOnline)
            .ThenBy(f => f.Login, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        _friendsView.SetFriends(sorted);
        _lobbyFriends.SetFriends(sorted);
        _popup.SetFriends(sorted);
    }

    private async void Send(IMessage message, Action<string>? showError = null)
    {
        try
        {
            await _server.SendAsync(message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            (showError ?? Notify)("Нет соединения с сервером.");
        }
    }
}

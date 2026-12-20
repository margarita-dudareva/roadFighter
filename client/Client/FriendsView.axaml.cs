using Avalonia.Controls;
using Avalonia.Threading;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Экран «Друзья»: список друзей с онлайн-статусом, заявки, поиск игрока и список идущих заездов, которые можно посмотреть.
/// </summary>
public sealed partial class FriendsView : UserControl
{
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(4) };

    public FriendsView()
    {
        InitializeComponent();
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            Notice.IsVisible = false;
        };
        OnlinePlayers.AddFriendRequested += login => AddFriendRequested?.Invoke(login);
        OnlineRaces.WatchRequested += roomId => WatchRaceRequested?.Invoke(roomId);
        FriendsList.RequestAnswered += (request, accept) => RequestAnswered?.Invoke(request, accept);
        FriendsList.AddToTeamRequested += login => AddToTeamRequested?.Invoke(login);
        FindFriend.AddFriendRequested += login => AddFriendRequested?.Invoke(login);
        FindFriend.SearchRequested += query => SearchRequested?.Invoke(query);
    }

    public event EventHandler? BackRequested;

    /// <summary>Нажата «добавить в друзья» в колонке «Игроки онлайн»; аргумент — ник.</summary>
    public event Action<string>? AddFriendRequested;

    /// <summary>Поиск игрока по нику или id.</summary>
    public event Action<string>? SearchRequested;
    public event Action<int>? WatchRaceRequested;

    public void ShowSearchResult(PlayerFoundMessage player) => FindFriend.ShowFound(player);

    public void ShowSearchMessage(string text) => FindFriend.ShowMessage(text);

    /// <summary>Нажата «добавить в команду» у друга, который онлайн; аргумент — ник.</summary>
    public event Action<string>? AddToTeamRequested;

    /// <summary>Ответ на заявку в друзья («да» / «нет»).</summary>
    public event Action<FriendRequestInfo, bool>? RequestAnswered;

    public void SetRequests(IEnumerable<FriendRequestInfo> requests) => FriendsList.SetRequests(requests);

    public void SetFriends(IEnumerable<FriendInfo> friends) => FriendsList.SetFriends(friends);

    /// <summary>Показывает короткое сообщение внизу вкладки; через несколько секунд оно исчезает.</summary>
    public void ShowNotice(string text)
    {
        Notice.Text = text;
        Notice.IsVisible = true;
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    public void SetOnlinePlayers(IEnumerable<OnlinePlayerInfo> players) => OnlinePlayers.SetPlayers(players);
    public void SetOnlineRaces(IReadOnlyList<LiveRaceInfo> races) => OnlineRaces.SetRaces(races);

    public void RaiseBack() => BackRequested?.Invoke(this, EventArgs.Empty);

    protected override void OnApplyTemplate(Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        BackButton.PointerPressed += (_, _) => RaiseBack();
    }
}

using Avalonia.Controls;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

public sealed partial class FriendsView : UserControl
{
    public FriendsView()
    {
        InitializeComponent();
        OnlinePlayers.AddFriendRequested += login => AddFriendRequested?.Invoke(login);
        FriendsList.AddToTeamRequested += login => AddToTeamRequested?.Invoke(login);
        FindFriend.AddFriendRequested += login => AddFriendRequested?.Invoke(login);
        FindFriend.SearchRequested += query => SearchRequested?.Invoke(query);
    }

    public event EventHandler? BackRequested;

    /// <summary>Нажата «добавить в друзья» в колонке «Игроки онлайн»; аргумент — ник.</summary>
    public event Action<string>? AddFriendRequested;

    /// <summary>Поиск игрока по нику или id в колонке «Найти друга».</summary>
    public event Action<string>? SearchRequested;

    public void ShowSearchResult(PlayerFoundMessage player) => FindFriend.ShowFound(player);

    public void ShowSearchMessage(string text) => FindFriend.ShowMessage(text);

    /// <summary>Нажата «добавить в команду» у друга, который онлайн; аргумент — ник.</summary>
    public event Action<string>? AddToTeamRequested;

    public void SetFriends(IEnumerable<FriendInfo> friends) => FriendsList.SetFriends(friends);

    public void SetOnlinePlayers(IEnumerable<OnlinePlayerInfo> players) => OnlinePlayers.SetPlayers(players);

    public void RaiseBack() => BackRequested?.Invoke(this, EventArgs.Empty);

    protected override void OnApplyTemplate(Avalonia.Controls.Primitives.TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        BackButton.PointerPressed += (_, _) => RaiseBack();
    }
}

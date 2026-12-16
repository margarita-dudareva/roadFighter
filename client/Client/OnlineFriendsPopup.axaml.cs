using Avalonia.Controls;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Окно «Друзья онлайн», которое открывается по кнопке «+» рядом с машиной: список друзей,
/// которые сейчас в сети, и кнопка «добавить в команду» (пригласить в комнату) у каждого.
/// </summary>
public sealed partial class OnlineFriendsPopup : UserControl
{
    public OnlineFriendsPopup()
    {
        InitializeComponent();
        Backdrop.PointerPressed += (_, _) => CloseRequested?.Invoke();
        CloseButton.PointerPressed += (_, _) => CloseRequested?.Invoke();
    }

    /// <summary>Закрыть окно (клик по затемнению, по «✕»).</summary>
    public event Action? CloseRequested;

    /// <summary>Нажата «добавить в команду» у друга; аргумент — его ник.</summary>
    public event Action<string>? InviteRequested;

    /// <summary>Показывает всех друзей из списка, которые онлайн.</summary>
    public void SetFriends(IEnumerable<FriendInfo> friends)
    {
        Rows.Children.Clear();
        foreach (var friend in friends.Where(f => f.IsOnline))
            Rows.Children.Add(CreateRow(friend));

        EmptyText.IsVisible = Rows.Children.Count == 0;
    }

    private Grid CreateRow(FriendInfo friend)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("34,*,Auto"), Height = ListRows.RowHeight };
        row.Children.Add(ListRows.StatusDot(online: true));
        row.Children.Add(ListRows.PlayerName(friend.Login).InColumn(1));
        row.Children.Add(ListRows.ActionButton("добавить в команду", 170, 15, () => InviteRequested?.Invoke(friend.Login)).InColumn(2));
        return row;
    }
}

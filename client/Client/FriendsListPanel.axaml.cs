using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Список друзей игрока: кружок статуса (зелёный — онлайн, красный — офлайн), ник и,
/// только для тех, кто онлайн, кнопка «добавить в команду».
/// </summary>
public sealed partial class FriendsListPanel : UserControl
{
    public FriendsListPanel() => InitializeComponent();

    /// <summary>Ответ на заявку в друзья: <c>true</c> — «да», <c>false</c> — «нет».</summary>
    public event Action<FriendRequestInfo, bool>? RequestAnswered;

    /// <summary>Показывает входящие заявки над списком друзей: «имя хочет с вами дружить. Добавить в друзья?» и кнопки «да» / «нет».</summary>
    public void SetRequests(IEnumerable<FriendRequestInfo> requests)
    {
        RequestRows.Children.Clear();
        foreach (var request in requests)
            RequestRows.Children.Add(CreateRequestRow(request));
    }

    /// <summary>Нажата «добавить в команду»; аргумент — ник друга.</summary>
    public event Action<string>? AddToTeamRequested;

    public void SetFriends(IEnumerable<FriendInfo> friends)
    {
        Rows.Children.Clear();
        foreach (var friend in friends)
            Rows.Children.Add(CreateRow(friend));
    }

    private StackPanel CreateRequestRow(FriendRequestInfo request)
    {
        var panel = new StackPanel { Spacing = 12, Width = 460, HorizontalAlignment = HorizontalAlignment.Left };

        panel.Children.Add(new TextBlock
        {
            Text = $"{request.FromLogin} хочет с вами дружить. Добавить в друзья?",
            FontSize = 26,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        buttons.Children.Add(CreateAnswerButton("да", request, accept: true));
        buttons.Children.Add(CreateAnswerButton("нет", request, accept: false));
        panel.Children.Add(buttons);
        return panel;
    }

    private Button CreateAnswerButton(string text, FriendRequestInfo request, bool accept) =>
        ListRows.ActionButton(text, 100, 18, () => RequestAnswered?.Invoke(request, accept));

    private Grid CreateRow(FriendInfo friend)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("30,174,158"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Height = ListRows.RowHeight,
        };

        row.Children.Add(ListRows.StatusDot(friend.IsOnline));
        row.Children.Add(ListRows.PlayerName(friend.Login).InColumn(1));
        if (friend.IsOnline)
            row.Children.Add(ListRows.ActionButton("добавить в команду", 158, 15, () => AddToTeamRequested?.Invoke(friend.Login)).InColumn(2));
        return row;
    }
}

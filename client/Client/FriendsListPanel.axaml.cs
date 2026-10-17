using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Список друзей игрока: кружок статуса (зелёный — онлайн, красный — офлайн), ник и,
/// только для тех, кто онлайн, кнопка «добавить в команду».
/// </summary>
public sealed partial class FriendsListPanel : UserControl
{
    private static readonly IBrush OnlineBrush = new SolidColorBrush(Color.Parse("#8CC77A"));
    private static readonly IBrush OfflineBrush = new SolidColorBrush(Color.Parse("#E88A99"));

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
            Foreground = Brushes.Black,
            TextWrapping = TextWrapping.Wrap,
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        buttons.Children.Add(CreateAnswerButton("да", request, accept: true));
        buttons.Children.Add(CreateAnswerButton("нет", request, accept: false));
        panel.Children.Add(buttons);
        return panel;
    }

    private Button CreateAnswerButton(string text, FriendRequestInfo request, bool accept)
    {
        var button = new Button
        {
            Content = text,
            Width = 100,
            Height = 43,
            Padding = new Thickness(0),
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.Black,
            Background = new SolidColorBrush(Color.Parse("#D9D9D9")),
            CornerRadius = new CornerRadius(0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        button.Click += (_, _) => RequestAnswered?.Invoke(request, accept);
        return button;
    }

    private Grid CreateRow(FriendInfo friend)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("30,174,158"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Height = 43,
        };

        row.Children.Add(new Ellipse
        {
            Width = 16,
            Height = 16,
            Fill = friend.IsOnline ? OnlineBrush : OfflineBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var name = new TextBlock
        {
            Text = friend.Login,
            FontSize = 32,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.Black,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);

        if (friend.IsOnline)
        {
            var button = new Button
            {
                Content = "добавить в команду",
                Width = 158,
                Height = 43,
                Padding = new Thickness(0),
                FontSize = 15,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.Black,
                Background = new SolidColorBrush(Color.Parse("#D9D9D9")),
                CornerRadius = new CornerRadius(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            button.Click += (_, _) => AddToTeamRequested?.Invoke(friend.Login);
            Grid.SetColumn(button, 2);
            row.Children.Add(button);
        }

        return row;
    }
}

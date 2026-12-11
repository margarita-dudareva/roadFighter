using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Окно «Друзья онлайн», которое открывается по кнопке «+» рядом с машиной: список друзей,
/// которые сейчас в сети, и кнопка «добавить в команду» (пригласить в комнату) у каждого.
/// </summary>
public sealed partial class OnlineFriendsPopup : UserControl
{
    private static readonly IBrush OnlineBrush = new SolidColorBrush(Color.Parse("#8CC77A"));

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
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("34,*,Auto"),
            Height = 43,
        };

        row.Children.Add(new Ellipse
        {
            Width = 16,
            Height = 16,
            Fill = OnlineBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var name = new TextBlock
        {
            Text = friend.Login,
            FontSize = 32,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);

        var button = new Button
        {
            Content = "добавить в команду",
            Width = 170,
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
        button.Click += (_, _) => InviteRequested?.Invoke(friend.Login);
        Grid.SetColumn(button, 2);
        row.Children.Add(button);

        return row;
    }
}

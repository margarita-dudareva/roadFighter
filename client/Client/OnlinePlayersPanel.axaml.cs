using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>Список игроков онлайн: ник и кнопка «добавить в друзья». Друзьям кнопка не показывается.</summary>
public sealed partial class OnlinePlayersPanel : UserControl
{
    public OnlinePlayersPanel() => InitializeComponent();

    /// <summary>Нажата «добавить в друзья»; аргумент — ник игрока.</summary>
    public event Action<string>? AddFriendRequested;

    public void SetPlayers(IEnumerable<OnlinePlayerInfo> players)
    {
        Rows.Children.Clear();
        foreach (var player in players)
            Rows.Children.Add(CreateRow(player));
    }

    private Grid CreateRow(OnlinePlayerInfo player)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("310,158"),
            Height = 43, // одинаковая высота строки с кнопкой и без неё
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        row.Children.Add(new TextBlock
        {
            Text = player.Login,
            FontSize = 32,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        });

        if (!player.IsFriend)
        {
            var button = new Button
            {
                Content = "добавить в друзья",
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
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            };
            button.Click += (_, _) => AddFriendRequested?.Invoke(player.Login);
            Grid.SetColumn(button, 1);
            row.Children.Add(button);
        }

        return row;
    }
}

using Avalonia.Controls;
using Avalonia.Layout;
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
            Height = ListRows.RowHeight, // одинаковая высота строки с кнопкой и без неё
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        row.Children.Add(ListRows.PlayerName(player.Login));
        if (!player.IsFriend)
            row.Children.Add(ListRows.ActionButton("добавить в друзья", 158, 15, () => AddFriendRequested?.Invoke(player.Login)).InColumn(1));
        return row;
    }
}

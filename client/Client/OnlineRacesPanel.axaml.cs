using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Список «Заезды онлайн» на экране друзей — вход в зрительский режим. Лобби периодически запрашивает у сервера
/// <c>GetLiveRaces</c> и передаёт ответ сюда; кнопка «Смотреть» поднимает <see cref="WatchRequested"/>,
/// а <see cref="RacePresenter.WatchRace"/> шлёт серверу <c>WatchRace</c>.
/// </summary>
public sealed partial class OnlineRacesPanel : UserControl
{
    private static readonly IBrush PanelBrush = new SolidColorBrush(Color.Parse("#ED201428"));
    private static readonly IBrush FrameBrush = new SolidColorBrush(Color.Parse("#684875"));
    private static readonly IBrush WatchBrush = new SolidColorBrush(Color.Parse("#59386F"));
    private IReadOnlyList<LiveRaceInfo> _races = [];

    public OnlineRacesPanel() => InitializeComponent();

    /// <summary>Игрок нажал «Смотреть»: номер комнаты, чей заезд показать.</summary>
    public event Action<int>? WatchRequested;

    /// <summary>Обновляет список. Если ничего не поменялось, строки не пересоздаются — иначе список мигал бы при каждом опросе.</summary>
    public void SetRaces(IReadOnlyList<LiveRaceInfo> races)
    {
        if (_races.Count == races.Count && _races.Zip(races).All(pair =>
            pair.First.RoomId == pair.Second.RoomId && pair.First.Track == pair.Second.Track
            && pair.First.Logins.SequenceEqual(pair.Second.Logins)))
            return;

        _races = races;
        Rows.Children.Clear();
        Empty.IsVisible = races.Count == 0;
        foreach (var race in races)
            Rows.Children.Add(CreateRow(race));
    }

    /// <summary>Строка списка: название трассы, логины участников и кнопка «Смотреть».</summary>
    private Border CreateRow(LiveRaceInfo race)
    {
        var logins = string.Join(" · ", race.Logins);
        var labels = new StackPanel
        {
            Spacing = 5,
            Children =
            {
                new TextBlock { Text = Tracks.Name(race.Track), FontSize = 28, FontWeight = FontWeight.Bold,
                    Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = logins, FontSize = 22, Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        ToolTip.SetTip(labels, logins);
        var button = new Button
        {
            Content = "Смотреть", FontSize = 22, Foreground = Brushes.White, Background = WatchBrush,
            VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand),
        };
        button.Click += (_, _) => WatchRequested?.Invoke(race.RoomId);
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 16 };
        Grid.SetColumn(button, 1);
        layout.Children.Add(labels);
        layout.Children.Add(button);

        return new Border
        {
            Background = PanelBrush, BorderBrush = FrameBrush, BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(18, 14), Child = layout,
        };
    }
}

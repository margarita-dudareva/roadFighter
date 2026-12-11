using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Экран рекордов: топ-10 игроков по лучшему времени на трассе. Трассу выбирают вкладками сверху;
/// данные приходят от сервера (<see cref="TrackTopMessage"/>), окно только показывает их.
/// </summary>
public sealed partial class TrackTopPopup : UserControl
{
    public const int TopSize = 10;

    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#3E8E41"));
    private static readonly IBrush MyRowBrush = new SolidColorBrush(Color.Parse("#673E8E41"));
    private readonly Dictionary<Track, Button> _tabs = [];
    private Track _track = Track.Suburbs;

    public TrackTopPopup()
    {
        InitializeComponent();
        Backdrop.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            CloseRequested?.Invoke();
        };
        CloseButton.Click += (_, _) => CloseRequested?.Invoke();

        foreach (var track in Tracks.All)
        {
            var tab = new Button
            {
                Content = Tracks.Name(track),
                FontSize = 24,
                Margin = new Thickness(6),
                Padding = new Thickness(16, 8),
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            tab.Click += (_, _) => Open(track);
            Tabs.Children.Add(tab);
            _tabs.Add(track, tab);
        }
    }

    /// <summary>Выбрана трасса — пора запросить её топ у сервера.</summary>
    public event Action<Track>? TrackRequested;
    public event Action? CloseRequested;

    /// <summary>Логин вошедшего игрока: его строка подсвечивается.</summary>
    public string? MyLogin { get; set; }

    /// <summary>Открывает окно на трассе и запрашивает её топ (пока ответа нет — «загрузка…»).</summary>
    public void Open(Track track)
    {
        _track = track;
        Title.Text = $"Рекорды: {Tracks.Name(track)}";
        foreach (var (t, tab) in _tabs)
        {
            tab.Background = t == track ? SelectedBrush : Brushes.White;
            tab.Foreground = t == track ? Brushes.White : Brushes.Black;
        }

        ShowMessage("Загрузка…");
        IsVisible = true;
        TrackRequested?.Invoke(track);
    }

    public void Show(TrackTopMessage top)
    {
        if (top.Track != _track)
            return; // ответ на прошлую вкладку

        Rows.Children.Clear();
        if (top.Entries.Count == 0)
        {
            ShowMessage("На этой трассе ещё никто не финишировал.");
            return;
        }

        foreach (var entry in top.Entries)
            Rows.Children.Add(CreateRow(entry));
    }

    private Border CreateRow(TrackTopEntry entry)
    {
        var mine = string.Equals(entry.Login, MyLogin, StringComparison.CurrentCultureIgnoreCase);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("80,*,200") };
        grid.Children.Add(Cell($"{entry.Rank}.", 0, FontWeight.Bold));
        grid.Children.Add(Cell(entry.Login, 1, mine ? FontWeight.Bold : FontWeight.Normal));
        grid.Children.Add(Cell(Tracks.FormatTime(entry.RaceTimeMs), 2, FontWeight.Normal, TextAlignment.Right));
        return new Border
        {
            Child = grid,
            Padding = new Thickness(16, 6),
            CornerRadius = new CornerRadius(8),
            Background = mine ? MyRowBrush : Brushes.Transparent,
        };
    }

    private static TextBlock Cell(string text, int column, FontWeight weight, TextAlignment alignment = TextAlignment.Left)
    {
        var cell = new TextBlock
        {
            Text = text,
            FontSize = 32,
            FontWeight = weight,
            Foreground = Brushes.White,
            TextAlignment = alignment,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(cell, column);
        return cell;
    }

    private void ShowMessage(string text)
    {
        Rows.Children.Clear();
        Rows.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 30,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 60, 0, 0),
        });
    }
}

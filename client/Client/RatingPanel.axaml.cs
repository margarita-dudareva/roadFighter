using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Правая колонка лобби: для каждой из шести трасс — ник игрока с самым быстрым заездом и его время.
/// По клику на трассу открывается её топ-10 (<see cref="TrackClicked"/>).
/// </summary>
public sealed partial class RatingPanel : UserControl
{
    public RatingPanel()
    {
        InitializeComponent();
        SetRecords([]);
    }

    /// <summary>Показывает рекорды, пришедшие от сервера. Трассы без рекорда остаются с прочерком.</summary>
    public void SetRecords(IEnumerable<TrackRecordEntry> records)
    {
        var byTrack = records.ToDictionary(r => r.Track);
        TrackList.Children.Clear();

        foreach (var track in Tracks.All)
        {
            var text = byTrack.TryGetValue(track, out var record)
                ? $"{record.Login} {Tracks.FormatTime(record.RaceTimeMs)}"
                : "—";

            var row = new StackPanel
            {
                Spacing = 2,
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = Brushes.Transparent, // чтобы клик ловился по всей строке
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            row.Children.Add(Label(Tracks.Name(track), 30, FontWeight.Bold));
            row.Children.Add(Label(text, 22, FontWeight.Normal));
            ToolTip.SetTip(row, "Топ-10 трассы");
            row.PointerPressed += (_, _) => TrackClicked?.Invoke(track);
            TrackList.Children.Add(row);
        }
    }

    /// <summary>Нажата трасса — показать её топ-10.</summary>
    public event Action<Track>? TrackClicked;

    private static TextBlock Label(string text, double size, FontWeight weight) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = Brushes.White,
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
    };
}

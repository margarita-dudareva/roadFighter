using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Правая колонка лобби: для каждой из шести трасс — ник игрока с самым быстрым заездом и его время.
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

            var row = new StackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
            row.Children.Add(Label(Tracks.Name(track), 30, FontWeight.Bold));
            row.Children.Add(Label(text, 22, FontWeight.Normal));
            TrackList.Children.Add(row);
        }
    }

    private static TextBlock Label(string text, double size, FontWeight weight) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = Brushes.Black,
        TextAlignment = TextAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
    };
}

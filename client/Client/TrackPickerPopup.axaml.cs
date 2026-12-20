using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RoadFighter.Client.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Окно выбора трассы с картинками-превью. «Сельская местность» закрыта замком, пока игрок не доедет до финиша
/// на 5 других трассах; замок здесь только подсказка — выбрать закрытую трассу не даст сервер.
/// </summary>
public sealed partial class TrackPickerPopup : UserControl
{
    private static readonly IBrush PlaceholderBrush = new SolidColorBrush(Color.Parse("#D5D5D5"));
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#4A784B"));
    private readonly Dictionary<Track, Button> _cards = [];
    private readonly Dictionary<Track, Bitmap> _previews = [];
    private readonly Dictionary<Track, (Border Overlay, TextBlock Text)> _locks = [];

    public TrackPickerPopup()
    {
        InitializeComponent();
        Backdrop.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            CloseRequested?.Invoke();
        };
        CloseButton.Click += (_, _) => CloseRequested?.Invoke();

        var index = 0;
        foreach (var track in Tracks.All)
        {
            var card = CreateCard(track);
            Grid.SetRow(card, index / 2);
            Grid.SetColumn(card, index % 2);
            Cards.Children.Add(card);
            _cards.Add(track, card);
            index++;
        }
    }

    public event Action<Track>? TrackSelected;
    public event Action? CloseRequested;

    public Bitmap? PreviewFor(Track track) => _previews.GetValueOrDefault(track);

    /// <summary>Показывает окно. Замок «Сельской местности» — по пройденным трассам (сервер проверяет то же самое).</summary>
    public void Open(Track selected, IReadOnlyCollection<Track> finished)
    {
        foreach (var (track, card) in _cards)
        {
            card.BorderBrush = track == selected ? SelectedBrush : Brushes.Transparent;
            if (!_locks.TryGetValue(track, out var trackLock))
                continue;

            var left = Tracks.TracksLeftToUnlock(finished);
            var locked = !Tracks.IsUnlocked(track, finished);
            trackLock.Overlay.IsVisible = locked;
            trackLock.Text.Text = $"Закрыто\nпройдите ещё {left} {TracksWord(left)}";
            card.IsEnabled = TrackProfiles.IsAvailable(track) && !locked;
        }

        IsVisible = true;
        if (_cards.TryGetValue(selected, out var current) && current.IsEnabled)
            current.Focus();
        else
            CloseButton.Focus();
    }

    private Button CreateCard(Track track)
    {
        var available = TrackProfiles.IsAvailable(track);
        Control artwork;
        if (available)
        {
            var profile = TrackProfiles.Create(track, seed: 0);
            using var stream = AssetLoader.Open(TrackProfiles.TextureUri(profile, profile.TrackTexture));
            var preview = Bitmap.DecodeToWidth(stream, 480);
            _previews.Add(track, preview);
            artwork = new Image { Source = preview, Stretch = Stretch.UniformToFill };
        }
        else
        {
            artwork = new TextBlock
            {
                Text = "Скоро",
                FontSize = 25,
                Foreground = Brushes.DimGray,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var picture = new Grid();
        picture.Children.Add(artwork);
        if (track == Track.Countryside)
        {
            // Замок поверх картинки: виден, пока не пройдено нужное число других трасс.
            var lockText = new TextBlock
            {
                FontSize = 26,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var overlay = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)),
                Child = lockText,
                IsVisible = false
            };
            picture.Children.Add(overlay);
            _locks.Add(track, (overlay, lockText));
        }

        var content = new StackPanel { Spacing = 19 };
        content.Children.Add(new Border
        {
            Width = 456,
            Height = 174,
            ClipToBounds = true,
            Background = PlaceholderBrush,
            Child = picture
        });
        content.Children.Add(new TextBlock
        {
            Text = Tracks.Name(track),
            TextAlignment = TextAlignment.Center,
            FontSize = 38,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White
        });

        var button = new Button
        {
            Name = $"TrackOption{track}",
            Content = content,
            IsEnabled = available,
            Padding = new Thickness(10),
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(0),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        button.Click += (_, _) => TrackSelected?.Invoke(track);
        return button;
    }

    private static string TracksWord(int count) =>
        (count % 10, count % 100) switch
        {
            (1, not 11) => "трассу",
            (2 or 3 or 4, not (12 or 13 or 14)) => "трассы",
            _ => "трасс",
        };
}

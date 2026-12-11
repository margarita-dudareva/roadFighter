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

public sealed partial class TrackPickerPopup : UserControl
{
    private static readonly IBrush PlaceholderBrush = new SolidColorBrush(Color.Parse("#D5D5D5"));
    private static readonly IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#4A784B"));
    private readonly Dictionary<Track, Button> _cards = [];
    private readonly Dictionary<Track, Bitmap> _previews = [];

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

    public void Open(Track selected)
    {
        foreach (var (track, card) in _cards)
            card.BorderBrush = track == selected ? SelectedBrush : Brushes.Transparent;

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

        var content = new StackPanel { Spacing = 19 };
        content.Children.Add(new Border
        {
            Width = 456,
            Height = 174,
            ClipToBounds = true,
            Background = PlaceholderBrush,
            Child = artwork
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
}

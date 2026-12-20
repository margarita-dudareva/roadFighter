using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Экран достижений и коллекции болидов. Ачивки выдаёт только сервер (по событиям заезда), клиент их лишь
/// показывает: полученные — из профиля (<see cref="SetProfile"/>), новые — по сообщению <c>AchievementUnlocked</c>
/// (<see cref="Unlock"/>). За каждую ачивку сервер начисляет монеты; сумма — в <see cref="AchievementCodes.RewardCoins"/>.
/// </summary>
public sealed partial class AchievementsView : UserControl
{
    private static readonly IBrush FrameBrush = new SolidColorBrush(Color.Parse("#684875"));
    private static readonly IBrush CardBrush = new SolidColorBrush(Color.Parse("#ED201428"));
    private static readonly IBrush DescriptionBrush = new SolidColorBrush(Color.Parse("#E5D9EC"));
    private static readonly IBrush EarnedBrush = new SolidColorBrush(Color.Parse("#FFD695"));
    private static readonly string RewardText = $"+{AchievementCodes.RewardCoins.ToString("N0", CultureInfo.GetCultureInfo("ru-RU"))} монет";
    private readonly HashSet<string> _earned = [];
    private readonly Dictionary<string, (Border Frame, Image Icon, TextBlock Status, string? Unavailable)> _cards = [];
    private readonly Dictionary<Track, Image> _bolides = [];
    private IReadOnlySet<Track> _collected = new HashSet<Track>();
    private bool _profileLoaded;

    public event Action? BackRequested;

    public AchievementsView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) => BackRequested?.Invoke();

        AddCard(AchievementCodes.NoTrafficHits, "Аккуратист", "Пройди трассу, не задев ни одной машины трафика.");
        AddCard(AchievementCodes.NoSkids, "Без заноса", "Пройди трассу без единого заноса.");
        foreach (var (seconds, code) in AchievementCodes.CleanDrivingMilestones)
            AddCard(code, $"Чистая езда {seconds}", $"Проедь {seconds} секунд подряд без столкновений и заносов.");
        AddCard(AchievementCodes.AllRaceCoins, "Скупой рыцарь", "Собери все монетки на трассе за один заезд и не потеряй ни одной.");
        var availableTracks = Tracks.All.Count(TrackLayout.IsAvailable);
        AddCard(AchievementCodes.AllTracksFinished, "Гонщик-путешественник", "Финишируй на каждой из 6 трасс.",
            availableTracks < Tracks.All.Count() ? $"Доступно {availableTracks} из 6 трасс" : null);
        AddCard(AchievementCodes.AllBolides, "Охотник за болидами",
            $"Поймай болид на каждой из {BolideCollection.Total} трасс с финишем — он обгоняет тебя один раз за заезд.");

        foreach (var track in BolideCollection.Tracks)
        {
            var appearance = TrackProfile.ForRace(track).Appearance;
            var image = new Image
            {
                Source = Game.SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{appearance.Theme}/cars/bolide.png",
                    64, rotate180: !appearance.BolideFacesUp),
                Height = 64,
            };
            ToolTip.SetTip(image, $"Болид трассы «{Tracks.Name(track)}»");
            _bolides.Add(track, image);
            Bolides.Children.Add(image);
        }
        UpdateCards();
    }

    public void Open()
    {
        IsVisible = true;
        BackButton.Focus();
    }

    /// <summary>Новый профиль с сервера: какие ачивки уже есть и какие болиды пойманы.</summary>
    public void SetProfile(ProfileMessage? profile)
    {
        _profileLoaded = profile is not null;
        _earned.Clear();
        if (profile is not null)
            _earned.UnionWith(profile.Achievements.Select(achievement => achievement.Code));
        _collected = BolideCollection.Collected(profile?.Inventory ?? []);
        UpdateCards();
    }

    /// <summary>Сервер сообщил о новой ачивке — карточка сразу становится полученной.</summary>
    public void Unlock(AchievementInfo achievement)
    {
        if (_earned.Add(achievement.Code))
            UpdateCards();
    }

    private void AddCard(string code, string title, string description, string? unavailable = null)
    {
        var status = new TextBlock { FontSize = 21, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var details = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = title, FontSize = 32, FontWeight = FontWeight.Bold,
                    Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = description, FontSize = 25, Foreground = DescriptionBrush,
                    TextWrapping = TextWrapping.Wrap },
            },
        };
        var reward = new TextBlock { Text = RewardText, FontSize = 21, FontWeight = FontWeight.SemiBold, Foreground = EarnedBrush };
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        Grid.SetColumn(reward, 1);
        footer.Children.Add(status);
        footer.Children.Add(reward);

        // иконка ачивки (assets/categories/achievements/<код>.png); пока не получена — бледная
        var icon = new Image
        {
            Source = new Bitmap(AssetLoader.Open(new Uri($"avares://RoadFighter.Client/Assets/Achievements/{code}.png"))),
            Width = 80,
            Height = 80,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
        };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 18 };
        Grid.SetColumn(details, 1);
        header.Children.Add(icon);
        header.Children.Add(details);

        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 18 };
        Grid.SetRow(footer, 1);
        layout.Children.Add(header);
        layout.Children.Add(footer);

        var frame = new Border
        {
            Margin = new Thickness(10),
            Padding = new Thickness(24),
            MinHeight = 188,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(10),
            Background = CardBrush,
            Child = layout,
        };
        _cards.Add(code, (frame, icon, status, unavailable));
        Cards.Children.Add(frame);
    }

    private void UpdateCards()
    {
        var earnedCount = 0;
        foreach (var (code, (frame, icon, status, unavailable)) in _cards)
        {
            var earned = _earned.Contains(code);
            if (earned)
                earnedCount++;
            status.Text = earned ? "Получено" : unavailable ?? (_profileLoaded ? "Не получено" : null);
            status.Foreground = earned ? EarnedBrush : DescriptionBrush;
            frame.BorderBrush = earned ? EarnedBrush : FrameBrush;
            icon.Opacity = earned ? 1 : 0.35;
        }

        Progress.IsVisible = _profileLoaded;
        EarnedCount.Text = $"Получено {earnedCount} из {_cards.Count}";

        BolideCount.Text = $"Коллекция болидов {_collected.Count}/{BolideCollection.Total}";
        foreach (var (track, image) in _bolides)
            image.Opacity = _collected.Contains(track) ? 1 : 0.25;
    }
}

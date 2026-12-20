using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RoadFighter.Client.Game;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Магазин: скины машины и улучшения (скорость, разгон, управляемость). Экран только просит — кнопка поднимает
/// <see cref="SkinRequested"/> или <see cref="UpgradeRequested"/>, лобби шлёт запрос серверу. Хватает ли монет
/// и какой уровень следующий, решает сервер; ответ приходит в <see cref="FinishSelection"/> или <see cref="FinishUpgrade"/>,
/// а новый баланс — в <see cref="SetProfile"/>. Пока ждём ответ, кнопка заблокирована, чтобы не купить дважды.
/// </summary>
public sealed partial class SkinShopView : UserControl
{
    private static readonly IBrush FrameBrush = new SolidColorBrush(Color.Parse("#4B2864"));
    private static readonly IBrush CardBrush = new SolidColorBrush(Color.Parse("#D920142C"));
    private static readonly IBrush SelectBrush = new SolidColorBrush(Color.Parse("#57366E"));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#FFABAD"));
    private readonly Dictionary<byte, Button> _buttons = [];
    private readonly Dictionary<UpgradeKind, (Button Buy, TextBlock Level, TextBlock Price)> _upgrades = [];
    private ProfileMessage? _profile;
    // запрос отправлен, ответа ещё нет
    private byte? _pendingSkin;
    private UpgradeKind? _pendingUpgrade;

    public event Action? BackRequested;
    public event Action<byte>? SkinRequested;
    public event Action<UpgradeKind>? UpgradeRequested;

    public SkinShopView()
    {
        InitializeComponent();
        BackButton.Click += (_, _) => BackRequested?.Invoke();
    }

    public void Open()
    {
        if (_buttons.Count == 0)
        {
            using var stream = AssetLoader.Open(new Uri("avares://RoadFighter.Client/Assets/Lobby/money.png"));
            var coin = new Bitmap(stream);
            for (byte number = CarSkins.Starter; number <= CarSkins.Count; number++)
                Cards.Children.Add(CreateCard(number, coin));
            foreach (var kind in CarUpgrades.All)
                UpgradeCards.Children.Add(CreateUpgradeCard(kind, coin));
        }

        if (_pendingSkin is null && _pendingUpgrade is null)
            Status.Text = string.Empty;
        UpdateButtons();
        IsVisible = true;
        BackButton.Focus();
    }

    public void SetProfile(ProfileMessage? profile)
    {
        _profile = profile;
        Balance.Text = profile?.Coins.ToString("N0") ?? "—";
        if (profile is null)
        {
            _pendingSkin = null;
            _pendingUpgrade = null;
            Status.Text = string.Empty;
        }
        UpdateButtons();
    }

    /// <summary>Ответ сервера на выбор или покупку скина: текст результата под карточками.</summary>
    public void FinishSelection(SkinSelectionResultMessage result)
    {
        if (_pendingSkin != result.SkinNumber)
            return;

        _pendingSkin = null;
        Status.Foreground = result.Success ? Brushes.White : ErrorBrush;
        Status.Text = result.Message;
        UpdateButtons();
    }

    /// <summary>Ответ сервера на покупку улучшения: новый уровень или причина отказа.</summary>
    public void FinishUpgrade(UpgradeResultMessage result)
    {
        if (_pendingUpgrade != result.Kind)
            return;

        _pendingUpgrade = null;
        Status.Foreground = result.Success ? Brushes.White : ErrorBrush;
        Status.Text = result.Message;
        UpdateButtons();
    }

    private Border CreateUpgradeCard(UpgradeKind kind, Bitmap coin)
    {
        var effect = kind switch
        {
            UpgradeKind.MaxSpeed => $"+{CarUpgrades.SpeedPerLevel:P0} к максимальной скорости за уровень",
            UpgradeKind.Acceleration => $"+{CarUpgrades.AccelerationPerLevel:P0} к разгону за уровень",
            _ => $"+{CarUpgrades.HandlingPerLevel:P0} к скорости поворота за уровень",
        };
        var level = new TextBlock { FontSize = 22, Foreground = Brushes.White };
        var priceText = new TextBlock { FontSize = 24, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        var price = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { priceText, new Image { Source = coin, Width = 27, Height = 27, VerticalAlignment = VerticalAlignment.Center } },
        };
        var buy = new Button
        {
            Content = "Купить",
            FontSize = 23,
            MinWidth = 120,
            Background = SelectBrush,
            Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        buy.Click += (_, _) =>
        {
            _pendingUpgrade = kind;
            Status.Foreground = Brushes.White;
            Status.Text = "Покупаем улучшение…";
            UpdateButtons();
            UpgradeRequested?.Invoke(kind);
        };
        _upgrades.Add(kind, (buy, level, priceText));

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(buy, 1);
        footer.Children.Add(price);
        footer.Children.Add(buy);

        return new Border
        {
            Margin = new Thickness(10),
            Padding = new Thickness(18, 12, 18, 14),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(4),
            BorderBrush = FrameBrush,
            Background = CardBrush,
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 12,
                        Children =
                        {
                            new Image { Source = UpgradeIcon(kind), Width = 44, Height = 44, VerticalAlignment = VerticalAlignment.Center },
                            new TextBlock { Text = CarUpgrades.NameFor(kind), FontSize = 24, FontWeight = FontWeight.SemiBold,
                                Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
                        },
                    },
                    new TextBlock { Text = effect, FontSize = 18, Foreground = Brushes.LightGray, TextWrapping = TextWrapping.Wrap },
                    level,
                    footer,
                },
            },
        };
    }

    /// <summary>Иконка улучшения из assets/categories/upgrades (рисует tools/art/make_all.py).</summary>
    private static Bitmap UpgradeIcon(UpgradeKind kind)
    {
        var file = kind switch
        {
            UpgradeKind.MaxSpeed => "max_speed",
            UpgradeKind.Acceleration => "acceleration",
            _ => "handling",
        };
        return new Bitmap(AssetLoader.Open(new Uri($"avares://RoadFighter.Client/Assets/Upgrades/{file}.png")));
    }

    private Border CreateCard(byte number, Bitmap coin)
    {
        var image = new Image
        {
            Source = SpriteLoader.CropToVisibleBounds(CarImages.Lobby(number)),
            Height = 126,
            MaxWidth = 390,
            Stretch = Stretch.Uniform,
        };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.None);

        var price = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = CarSkins.Price.ToString("N0"), FontSize = 24, Foreground = Brushes.White,
                    VerticalAlignment = VerticalAlignment.Center },
                new Image { Source = coin, Width = 27, Height = 27, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var action = new Button
        {
            FontSize = 23,
            MinWidth = 140,
            Background = SelectBrush,
            Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = new Cursor(StandardCursorType.Hand),
        };
        action.Click += (_, _) =>
        {
            _pendingSkin = number;
            Status.Foreground = Brushes.White;
            Status.Text = "Сохраняем выбор…";
            UpdateButtons();
            SkinRequested?.Invoke(number);
        };
        _buttons.Add(number, action);

        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(action, 1);
        footer.Children.Add(price);
        footer.Children.Add(action);

        return new Border
        {
            Margin = new Thickness(10),
            Padding = new Thickness(22, 12, 22, 16),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(4),
            BorderBrush = FrameBrush,
            Background = CardBrush,
            Child = new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = $"Скин {number:00}", FontSize = 22, FontWeight = FontWeight.SemiBold,
                        Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
                    image,
                    footer,
                },
            },
        };
    }

    private void UpdateButtons()
    {
        var items = _profile?.Inventory ?? [];
        var levels = CarUpgrades.LevelsFrom(items);
        foreach (var (kind, (buy, levelText, priceText)) in _upgrades)
        {
            var level = levels[kind];
            var maxed = level >= CarUpgrades.MaxLevel;
            var cost = maxed ? 0 : CarUpgrades.PriceFor((byte)(level + 1));
            levelText.Text = $"Уровень {level} из {CarUpgrades.MaxLevel}";
            priceText.Text = maxed ? "—" : cost.ToString("N0");
            buy.Content = maxed ? "Максимум" : "Купить";
            buy.IsEnabled = _profile is not null && _pendingUpgrade is null && _pendingSkin is null && !maxed && _profile.Coins >= cost;
            ToolTip.SetTip(buy, _profile is not null && !maxed && _profile.Coins < cost ? "Недостаточно монет" : null);
        }

        var selected = CarSkins.EquippedNumber(items);
        var owned = items.Where(item => item.Type == ItemType.Skin && item.Quantity > 0)
            .Select(item => CarSkins.NumberFor(item.Code)).ToHashSet();
        owned.Add(CarSkins.Starter);
        foreach (var (number, button) in _buttons)
        {
            var equipped = number == selected;
            var purchased = owned.Contains(number);
            button.Content = equipped ? "Выбран" : purchased ? "Выбрать" : "Купить";
            button.IsEnabled = _profile is not null && _pendingSkin is null && _pendingUpgrade is null && !equipped
                && (purchased || _profile.Coins >= CarSkins.Price);
            ToolTip.SetTip(button, _profile is not null && !purchased && _profile.Coins < CarSkins.Price
                ? "Недостаточно монет" : null);
        }
    }
}

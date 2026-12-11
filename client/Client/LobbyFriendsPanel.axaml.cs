using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

/// <summary>
/// Короткий список друзей онлайн на главном экране лобби: зелёный кружок, ник и «+»
/// (пригласить в комнату, играть вместе). Показывает не больше <see cref="MaxFriends"/> первых друзей.
/// </summary>
public sealed partial class LobbyFriendsPanel : UserControl
{
    public const int MaxFriends = 3;

    private static readonly IBrush OnlineBrush = new SolidColorBrush(Color.Parse("#8CC77A"));
    private static readonly Lazy<Bitmap> PlusIcon = new(() => new Bitmap(AssetLoader.Open(new Uri("avares://RoadFighter.Client/Assets/plus.png"))));

    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(4) };

    public LobbyFriendsPanel()
    {
        InitializeComponent();
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            Notice.IsVisible = false;
        };
    }

    /// <summary>Показывает короткое сообщение под списком; через несколько секунд оно исчезает.</summary>
    public void ShowNotice(string text)
    {
        Notice.Text = text;
        Notice.IsVisible = true;
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    /// <summary>Нажат «+» у друга; аргумент — его ник.</summary>
    public event Action<string>? InviteRequested;

    /// <summary>Берёт из списка первых друзей, которые онлайн (не больше трёх), и показывает их.</summary>
    public void SetFriends(IEnumerable<FriendInfo> friends)
    {
        Rows.Children.Clear();
        foreach (var friend in friends.Where(f => f.IsOnline).Take(MaxFriends))
            Rows.Children.Add(CreateRow(friend));
    }

    private Grid CreateRow(FriendInfo friend)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("26,128,Auto"),
            Height = 40,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        row.Children.Add(new Avalonia.Controls.Shapes.Ellipse
        {
            Width = 14,
            Height = 14,
            Fill = OnlineBrush,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var name = new TextBlock
        {
            Text = friend.Login,
            FontSize = 30,
            Foreground = Brushes.White,
            MaxWidth = 124,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);

        var plus = new Border
        {
            Width = 40,
            Height = 40,
            Background = Brushes.Transparent,
            Margin = new Thickness(10, 0, 0, 0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Border
            {
                Width = 30,
                Height = 30,
                Background = Brushes.White,
                OpacityMask = new ImageBrush { Source = PlusIcon.Value, Stretch = Stretch.Uniform },
            },
        };
        ToolTip.SetTip(plus, "Пригласить в комнату");
        plus.PointerPressed += (_, _) => InviteRequested?.Invoke(friend.Login);
        Grid.SetColumn(plus, 2);
        row.Children.Add(plus);

        return row;
    }
}

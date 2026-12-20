using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace RoadFighter.Client;

/// <summary>
/// Панель чата команды в лобби: сообщения игроков комнаты. Видна, только пока в комнате есть напарник
/// (<see cref="SetTeamAvailable"/>); во время заезда тот же чат — поверх поля (Enter).
/// </summary>
public sealed partial class RoomChatPanel : UserControl
{
    private static readonly IBrush NoticeBrush = new SolidColorBrush(Color.Parse("#FFABAD"));
    private static readonly IBrush MineBrush = new SolidColorBrush(Color.Parse("#B4E6A7"));
    private static readonly IBrush TimeBrush = new SolidColorBrush(Color.Parse("#9C8FA8"));

    /// <summary>Сколько последних строк держать.</summary>
    private const int MaxLines = 50;

    private RoomChat? _room;

    public RoomChatPanel()
    {
        InitializeComponent();
        SendButton.Click += (_, _) => SendInput();
        Input.KeyDown += OnInputKeyDown;
        IsVisible = false;
    }

    public void Attach(RoomChat room)
    {
        _room = room;
        room.MessageAdded += m => AddLine(m.SenderLogin, m.Text);
        room.NoticeShown += AddNotice;
        room.Cleared += () => Lines.Children.Clear();
    }

    /// <summary>Чат есть, только пока в комнате есть напарник: одному переписываться не с кем.</summary>
    public void SetTeamAvailable(bool available)
    {
        if (IsVisible == available)
            return;
        IsVisible = available;
        if (available)
            Dispatcher.UIThread.Post(Scroll.ScrollToEnd, DispatcherPriority.Background);
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SendInput();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            // Esc не должен долетать до окна (там он закрывает экран), только убираем фокус со строки
            TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
            e.Handled = true;
        }
    }

    private void SendInput()
    {
        if (string.IsNullOrWhiteSpace(Input.Text))
            return;
        _room?.Send(Input.Text);
        Input.Text = string.Empty;
    }

    private void AddLine(string login, string text)
    {
        var mine = string.Equals(login, _room?.MyLogin, StringComparison.CurrentCultureIgnoreCase);
        Append(new TextBlock
        {
            FontSize = 24,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap,
            Inlines =
            [
                new Run($"{DateTime.Now:HH:mm} ") { FontSize = 18, Foreground = TimeBrush },
                new Run($"{login}: ") { FontWeight = FontWeight.Bold, Foreground = mine ? MineBrush : Brushes.White },
                new Run(text),
            ],
        });
    }

    /// <summary>Отказ сервера или клиента (длина, спам, нет связи).</summary>
    private void AddNotice(string text) =>
        Append(new TextBlock { Text = text, FontSize = 22, FontStyle = FontStyle.Italic, Foreground = NoticeBrush, TextWrapping = TextWrapping.Wrap });

    private void Append(TextBlock line)
    {
        Lines.Children.Add(line);
        if (Lines.Children.Count > MaxLines)
            Lines.Children.RemoveAt(0);
        // прокрутить после разметки новой строки, иначе её высота ещё неизвестна
        Dispatcher.UIThread.Post(Scroll.ScrollToEnd, DispatcherPriority.Background);
    }
}

using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace RoadFighter.Client;

/// <summary>
/// Панель чата в лобби: вкладка «Команда» (чат комнаты, есть только когда в комнате кто-то ещё) и «Общий»
/// (все вошедшие игроки). Строка ввода пишет в открытую вкладку.
/// </summary>
public sealed partial class RoomChatPanel : UserControl
{
    private static readonly IBrush NoticeBrush = new SolidColorBrush(Color.Parse("#FFABAD"));
    private static readonly IBrush MineBrush = new SolidColorBrush(Color.Parse("#B4E6A7"));
    private static readonly IBrush ActiveTabBrush = new SolidColorBrush(Color.Parse("#3E8E41"));
    private static readonly IBrush UnreadTabBrush = new SolidColorBrush(Color.Parse("#8A6D1F"));
    private static readonly IBrush TimeBrush = new SolidColorBrush(Color.Parse("#9C8FA8"));

    /// <summary>Сколько последних строк держать в каждой вкладке.</summary>
    private const int MaxLines = 50;

    private RoomChat? _room;
    private LobbyChat? _lobby;
    private Func<string?> _myLogin = () => null;
    private bool _teamAvailable;
    private bool _teamActive;
    private bool _teamUnread;
    private bool _lobbyUnread;

    public RoomChatPanel()
    {
        InitializeComponent();
        SendButton.Click += (_, _) => SendInput();
        Input.KeyDown += OnInputKeyDown;
        TeamTab.Click += (_, _) => ShowTeam(true);
        LobbyTab.Click += (_, _) => ShowTeam(false);
        SetTeamAvailable(false);
    }

    public void Attach(RoomChat room, LobbyChat lobby)
    {
        _room = room;
        _lobby = lobby;
        _myLogin = () => room.MyLogin;
        room.MessageAdded += m => AddLine(TeamLines, m.SenderLogin, m.Text, team: true);
        room.NoticeShown += AddNotice;
        room.Cleared += () => TeamLines.Children.Clear();
        lobby.MessageAdded += m => AddLine(LobbyLines, m.SenderLogin, m.Text, team: false);
        lobby.NoticeShown += AddNotice;
        lobby.Cleared += () => LobbyLines.Children.Clear();
    }

    /// <summary>Вкладка «Команда» есть, только пока в комнате есть напарник; появилась — открываем её.</summary>
    public void SetTeamAvailable(bool available)
    {
        if (available == _teamAvailable && TeamTab.IsVisible == available)
            return;

        _teamAvailable = available;
        TeamTab.IsVisible = available;
        ShowTeam(available);
    }

    private void ShowTeam(bool team)
    {
        _teamActive = team && _teamAvailable;
        if (_teamActive)
            _teamUnread = false;
        else
            _lobbyUnread = false;

        TeamLines.IsVisible = _teamActive;
        LobbyLines.IsVisible = !_teamActive;
        UpdateTabs();
        Dispatcher.UIThread.Post(Scroll.ScrollToEnd, DispatcherPriority.Background);
    }

    private void UpdateTabs()
    {
        TeamTab.Background = _teamActive ? ActiveTabBrush : _teamUnread ? UnreadTabBrush : Brushes.Transparent;
        LobbyTab.Background = !_teamActive ? ActiveTabBrush : _lobbyUnread ? UnreadTabBrush : Brushes.Transparent;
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
        if (_teamActive)
            _room?.Send(Input.Text);
        else
            _lobby?.Send(Input.Text);
        Input.Text = string.Empty;
    }

    private void AddLine(StackPanel lines, string login, string text, bool team)
    {
        var mine = string.Equals(login, _myLogin(), StringComparison.CurrentCultureIgnoreCase);
        Append(lines, new TextBlock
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

        // новое сообщение в закрытой вкладке — подсвечиваем её
        if (team != _teamActive)
        {
            if (team)
                _teamUnread = true;
            else
                _lobbyUnread = true;
            UpdateTabs();
        }
    }

    /// <summary>Отказ (длина, спам, нет связи) — в открытую вкладку: писали именно в неё.</summary>
    private void AddNotice(string text) =>
        Append(_teamActive ? TeamLines : LobbyLines,
            new TextBlock { Text = text, FontSize = 22, FontStyle = FontStyle.Italic, Foreground = NoticeBrush, TextWrapping = TextWrapping.Wrap });

    private void Append(StackPanel lines, TextBlock line)
    {
        lines.Children.Add(line);
        if (lines.Children.Count > MaxLines)
            lines.Children.RemoveAt(0);
        // прокрутить после разметки новой строки, иначе её высота ещё неизвестна
        if (lines.IsVisible)
            Dispatcher.UIThread.Post(Scroll.ScrollToEnd, DispatcherPriority.Background);
    }
}

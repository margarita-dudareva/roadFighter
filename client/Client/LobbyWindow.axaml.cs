using Avalonia.Controls;
using Avalonia.Input;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client;

public sealed partial class LobbyWindow : Window
{
    private readonly ServerConnection _server = ServerConnection.FromEnvironment();
    private readonly LobbyPresenter _lobby;

    public LobbyWindow()
    {
        InitializeComponent();
        KeyDown += OnKeyDown;
        Closed += (_, _) => _server.Dispose();

        _lobby = new LobbyPresenter(_server, Rating, Friends);

        Login.Attach(_server);
        Register.Attach(_server);
        Login.LoggedIn += _ =>
        {
            ShowLobby();
            _lobby.Start();
        };
        Login.RegisterRequested += () =>
        {
            Register.Reset();
            ShowOnly(Register);
        };
        Register.BackRequested += () =>
        {
            Login.Reset();
            ShowOnly(Login);
        };

        _server.Disconnected += reason =>
        {
            _lobby.Stop();
            ShowLogin($"Соединение потеряно: {reason}.");
        };

        FriendsTitle.PointerPressed += (_, _) => ShowFriends(true);
        Friends.BackRequested += (_, _) => ShowFriends(false);

        // RF_DEMO=1 — посмотреть интерфейс без сервера: пропускает вход и заполняет колонки тестовыми данными.
        if (Environment.GetEnvironmentVariable("RF_DEMO") == "1")
        {
            Friends.SetOnlinePlayers(Enumerable.Range(1, 40).Select(i => new OnlinePlayerInfo(i, $"Player{i}", i % 7 == 0)));
            Friends.SetFriends(Enumerable.Range(1, 30).Select(i => new FriendInfo(i, $"Friend{i}", i % 3 != 0, 0)));
            Friends.SearchRequested += query => Friends.ShowSearchResult(new PlayerFoundMessage(7, query, false, true));
            ShowLobby();
        }
    }

    private void ShowLobby()
    {
        Login.IsVisible = false;
        Register.IsVisible = false;
        Friends.IsVisible = false;
        LobbyView.IsVisible = true;
    }

    private void ShowLogin(string? message = null)
    {
        LobbyView.IsVisible = false;
        Friends.IsVisible = false;
        Register.IsVisible = false;
        Login.IsVisible = true;
        Login.Reset(message);
    }

    private void ShowOnly(Control screen)
    {
        Login.IsVisible = screen == Login;
        Register.IsVisible = screen == Register;
    }

    private void ShowFriends(bool visible)
    {
        Friends.IsVisible = visible;
        LobbyView.IsVisible = !visible;
        if (_server.IsConnected)
        {
            _lobby.SetFriendsTabOpen(visible);
            if (!visible)
                _lobby.RefreshLobby();
        }
    }

    // Esc: из регистрации — ко входу, из вкладки «Друзья» — в лобби, иначе закрыть окно (пока нет кнопки «Выход»).
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        if (Register.IsVisible)
        {
            Login.Reset();
            ShowOnly(Login);
        }
        else if (Friends.IsVisible)
            ShowFriends(false);
        else
            Close();
    }
}

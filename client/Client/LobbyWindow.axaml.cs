using Avalonia.Controls;
using Avalonia.Input;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

public sealed partial class LobbyWindow : Window
{
    private readonly ServerConnection _server = ServerConnection.FromEnvironment();
    private readonly LobbyPresenter _lobby;
    private TeammateInfo? _teammate;

    public LobbyWindow()
    {
        InitializeComponent();
        CarImage.Source = CarImages.Lobby(ItemCodes.StarterCar); // пока у всех стартовая машина
        KeyDown += OnKeyDown;
        Closed += (_, _) => _server.Dispose();

        _lobby = new LobbyPresenter(_server, Rating, Friends, LobbyFriends, FriendsPopup, InvitePopup, WarningPopup);

        Login.Attach(_server);
        Register.Attach(_server);
        Login.LoggedIn += _ => OnLoggedIn();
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

        PlayButton.Click += (_, _) => ShowGame(true);
        FriendsTitle.PointerPressed += (_, _) => ShowFriends(true);
        AddTeammateButton.PointerPressed += (_, _) => FriendsPopup.IsVisible = true;
        FriendsPopup.CloseRequested += () => FriendsPopup.IsVisible = false;
        _lobby.TeammateChanged += ShowTeammate;
        KickButton.PointerPressed += (_, _) =>
        {
            if (_teammate is { } teammate)
                _lobby.RemoveTeammate(teammate);
        };
        Friends.BackRequested += (_, _) => ShowFriends(false);

        // RF_DEMO=1 — посмотреть интерфейс без сервера: пропускает вход и заполняет колонки тестовыми данными.
        if (Environment.GetEnvironmentVariable("RF_DEMO") == "1")
        {
            Friends.SetOnlinePlayers(Enumerable.Range(1, 40).Select(i => new OnlinePlayerInfo(i, $"Player{i}", i % 7 == 0)));
            var demoFriends = Enumerable.Range(1, 30).Select(i => new FriendInfo(i, $"Friend{i}", i % 3 != 0, 0)).ToList();
            Friends.SetFriends(demoFriends);
            LobbyFriends.SetFriends(demoFriends);
            FriendsPopup.SetFriends(demoFriends);
            Friends.SearchRequested += query => Friends.ShowSearchResult(new PlayerFoundMessage(7, query, false, true));
            PlayerName.Text = "Demo";
            ShowLobby();
        }
        else if (BetaMode.TryGetUser() is { } betaUser)
        {
            Opened += async (_, _) => await SignInAsBetaUserAsync(betaUser);
        }
    }

    private void OnLoggedIn()
    {
        PlayerName.Text = _server.Session?.Login;
        ShowLobby();
        _lobby.Start();
    }

    /// <summary>
    /// Бета-режим: без ввода логина и пароля входим тестовым аккаунтом (создаём его, если нет)
    /// и сразу открываем лобби. Если сервер недоступен — остаётся обычный экран входа с ошибкой.
    /// </summary>
    private async Task SignInAsBetaUserAsync(string user)
    {
        Login.Reset($"Бета-режим: вход как {user}…", isError: false);

        var result = await _server.LoginAsync(user, BetaMode.Password);
        if (result.Session is null && result.Code == ErrorCode.InvalidCredentials)
        {
            // Аккаунта ещё нет — создаём (регистрация закрывает соединение) и входим.
            await _server.RegisterAsync(user, BetaMode.Password);
            result = await _server.LoginAsync(user, BetaMode.Password);
        }

        if (result.Session is not null)
            OnLoggedIn();
        else
            Login.Reset($"Бета-режим: не удалось войти как {user}. {result.Error}");
    }

    /// <summary>Машина напарника вместо «+», пока он в комнате; когда уходит — снова «+».</summary>
    private void ShowTeammate(TeammateInfo? teammate)
    {
        _teammate = teammate;
        var inRoom = teammate is not null;
        TeammateCar.IsVisible = inRoom;
        TeammateNameRow.IsVisible = inRoom;
        AddTeammateButton.IsVisible = !inRoom;
        MyCrown.IsVisible = teammate?.IAmHost == true;
        TeammateCrown.IsVisible = teammate?.TeammateIsHost == true;
        KickButton.IsVisible = inRoom; // хозяин удаляет напарника, приглашённый — выходит из команды
        ToolTip.SetTip(KickButton, teammate?.IAmHost == true ? "Удалить из команды" : "Выйти из команды");

        if (teammate is not null)
        {
            TeammateCar.Source ??= CarImages.Lobby(ItemCodes.StarterCar); // машины игроков пока одинаковые
            TeammateName.Text = teammate.Login;
        }
    }

    /// <summary>Игровое поле поверх лобби (пока — две одинаковые трассы для теста).</summary>
    private void ShowGame(bool visible)
    {
        Game.IsVisible = visible;
        if (visible)
            Game.Restart();
    }

    private void ShowLobby()
    {
        FriendsPopup.IsVisible = false;
        Login.IsVisible = false;
        Register.IsVisible = false;
        Friends.IsVisible = false;
        LobbyView.IsVisible = true;
    }

    private void ShowLogin(string? message = null)
    {
        FriendsPopup.IsVisible = false;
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
        if (e.Key != Key.Escape || InvitePopup.IsVisible)
            return; // на приглашение нужно ответить «да» или «нет»

        if (Game.IsVisible)
            ShowGame(false);
        else if (WarningPopup.IsVisible)
            WarningPopup.IsVisible = false;
        else if (FriendsPopup.IsVisible)
            FriendsPopup.IsVisible = false;
        else if (Register.IsVisible)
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

using Avalonia.Controls;
using Avalonia.Input;
using RoadFighter.Client.Game;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Главное окно после входа: лобби (машина, команда, выбор трассы, «Играть»), магазин, ачивки, друзья и игровое поле.
/// Окно только связывает экраны между собой; сетевую логику лобби ведёт <see cref="LobbyPresenter"/>, заезда — <see cref="RacePresenter"/>.
/// </summary>
public sealed partial class LobbyWindow : Window
{
    private readonly ServerConnection _server = ServerConnection.FromEnvironment();
    private readonly LobbyPresenter _lobby;
    private readonly RoomChat _chat;
    private readonly RacePresenter _race;
    private readonly bool _demo = Environment.GetEnvironmentVariable("RF_DEMO") == "1";
    private readonly string? _betaUser = BetaMode.TryGetUser();
    private TeammateInfo? _teammate;

    public LobbyWindow()
    {
        InitializeComponent();
        CarImage.Source = SpriteLoader.CropToVisibleBounds(CarImages.Lobby());
        KeyDown += OnKeyDown;
        Closed += (_, _) => _server.Dispose();

        _lobby = new LobbyPresenter(_server, Rating, Friends, LobbyFriends, FriendsPopup, InvitePopup, WarningPopup);
        _lobby.ProfileChanged += UpdateProfile;
        _lobby.AchievementUnlocked += Achievements.Unlock;
        Achievements.BackRequested += CloseAchievements;
        AchievementsButton.Click += (_, _) =>
        {
            LobbyView.IsVisible = false;
            Achievements.Open();
        };
        _lobby.SkinSelectionCompleted += SkinShop.FinishSelection;
        SkinShop.SkinRequested += _lobby.SelectSkin;
        _lobby.UpgradeCompleted += SkinShop.FinishUpgrade;
        SkinShop.UpgradeRequested += _lobby.BuyUpgrade;
        SkinShop.BackRequested += ShowLobby;
        UpgradeButton.Click += (_, _) =>
        {
            LobbyView.IsVisible = false;
            SkinShop.Open();
        };
        _chat = new RoomChat(_server);
        ChatPanel.Attach(_chat);
        _race = new RacePresenter(_server, Game, _chat);
        Friends.WatchRaceRequested += _race.WatchRace;
        _race.WatchUnavailable += message =>
        {
            Friends.ShowNotice(message);
            if (_server.IsConnected)
                _lobby.RefreshOnlineLists();
        };
        _race.Closed += () =>
        {
            GameChatInput.IsVisible = false;
            if (_server.IsConnected)
            {
                _lobby.RefreshLobby(); // после заезда могли измениться баланс и рекорды
                if (Friends.IsVisible)
                    _lobby.RefreshOnlineLists();
            }
        };
        Game.ChatInputRequested += OpenGameChat;
        GameChatInput.KeyDown += OnGameChatKeyDown;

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
            _race.Stop();
            _chat.Reset();
            GameChatInput.IsVisible = false;
            ShowLogin($"Соединение потеряно: {reason}.");
        };

        TrackPreviewButton.Click += (_, _) =>
        {
            LobbyView.IsEnabled = false;
            TrackPicker.Open(_lobby.SelectedTrack, _lobby.FinishedTracks);
        };
        TrackPicker.CloseRequested += CloseTrackPicker;
        TrackPicker.TrackSelected += track =>
        {
            _lobby.SelectTrack(track);
            CloseTrackPicker();
        };
        _lobby.TrackSelectionChanged += UpdateTrackPreview;
        UpdateTrackPreview();

        // Рейтинг: по клику на трассу — её топ-10
        Rating.TrackClicked += track =>
        {
            TrackTop.MyLogin = _server.Session?.Login;
            TrackTop.Open(track);
        };
        TrackTop.TrackRequested += _lobby.RequestTrackTop;
        TrackTop.CloseRequested += () => TrackTop.IsVisible = false;
        _lobby.TrackTopReceived += TrackTop.Show;

        // без сервера (RF_DEMO=1) — офлайн-тренировка на одной клавиатуре
        PlayButton.Click += (_, _) =>
        {
            if (_demo)
                _race.StartOffline(_lobby.SelectedTrack);
            else if (_betaUser is not null && _teammate is null)
                _race.StartOffline(_lobby.SelectedTrack, solo: true);
            else
                _lobby.Play();
        };
        _lobby.SearchingChanged += searching =>
        {
            PlayButton.Content = searching ? "Отмена" : "Играть";
            SearchHint.IsVisible = searching;
        };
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
        if (_demo)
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
        else if (_betaUser is { } betaUser)
        {
            Opened += async (_, _) => await SignInAsBetaUserAsync(betaUser);
        }
    }

    private void UpdateTrackPreview()
    {
        var track = _lobby.SelectedTrack;
        TrackPreviewImage.Source = TrackPicker.PreviewFor(track);
        TrackPreviewTitle.Text = Tracks.Name(track);
        TrackPreviewButton.IsEnabled = _lobby.CanSelectTrack;
        ToolTip.SetTip(TrackPreviewButton, _lobby.CanSelectTrack ? "Выбрать трассу" : "Трасса текущего заезда");
        if (!_lobby.CanSelectTrack && TrackPicker.IsVisible)
            CloseTrackPicker();
    }

    private void CloseTrackPicker()
    {
        TrackPicker.IsVisible = false;
        LobbyView.IsEnabled = true;
        TrackPreviewButton.Focus();
    }

    private void OnLoggedIn()
    {
        PlayerName.Text = _server.Session?.Login;
        ShowLobby();
        _lobby.Start();
    }

    private void UpdateProfile(ProfileMessage? profile)
    {
        CoinBalance.Text = profile?.Coins.ToString("N0") ?? "—";
        SkinShop.SetProfile(profile);
        Achievements.SetProfile(profile);
        var equipped = CarSkins.EquippedNumber(profile?.Inventory ?? []);
        if (Game.EquippedSkin != equipped)
        {
            Game.EquippedSkin = equipped;
            CarImage.Source = SpriteLoader.CropToVisibleBounds(CarImages.Lobby(equipped));
        }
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
        ChatPanel.SetTeamAvailable(inRoom); // чат команды — только когда есть с кем переписываться

        if (teammate is not null)
        {
            TeammateCar.Source ??= CarImages.Lobby();
            TeammateName.Text = teammate.Login;
        }
    }

    /// <summary>Enter во время заезда: строка ввода чата поверх игры (машина в это время едет без газа).</summary>
    private void OpenGameChat()
    {
        GameChatInput.Text = string.Empty;
        GameChatInput.IsVisible = true;
        GameChatInput.Focus();
    }

    private void OnGameChatKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape))
            return;

        if (e.Key == Key.Enter && !string.IsNullOrWhiteSpace(GameChatInput.Text))
            _chat.Send(GameChatInput.Text);
        GameChatInput.IsVisible = false;
        Game.Focus();
        e.Handled = true;
    }

    private void ShowLobby()
    {
        FriendsPopup.IsVisible = false;
        Login.IsVisible = false;
        Register.IsVisible = false;
        Friends.IsVisible = false;
        SkinShop.IsVisible = false;
        Achievements.IsVisible = false;
        LobbyView.IsVisible = true;
    }

    private void ShowLogin(string? message = null)
    {
        if (TrackPicker.IsVisible)
            CloseTrackPicker();
        TrackTop.IsVisible = false;
        FriendsPopup.IsVisible = false;
        LobbyView.IsVisible = false;
        Friends.IsVisible = false;
        SkinShop.IsVisible = false;
        Achievements.IsVisible = false;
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
        if (!visible)
            _race.CancelWatch();
        Friends.IsVisible = visible;
        LobbyView.IsVisible = !visible;
        if (_server.IsConnected)
        {
            _lobby.SetFriendsTabOpen(visible);
            if (!visible)
                _lobby.RefreshLobby();
        }
    }

    private void CloseAchievements()
    {
        ShowLobby();
        AchievementsButton.Focus();
    }

    // Esc: из регистрации — ко входу, из вкладки «Друзья» — в лобби, иначе закрыть окно (пока нет кнопки «Выход»).
    // На игровом поле Esc обрабатывает само поле: во время заезда уйти нельзя, после итогов — назад в лобби.
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || InvitePopup.IsVisible)
            return; // на приглашение нужно ответить «да» или «нет»

        if (Game.IsVisible)
        {
            if (!Game.IsRaceInProgress)
                _race.Close();
        }
        else if (WarningPopup.IsVisible)
            WarningPopup.IsVisible = false;
        else if (TrackPicker.IsVisible)
            CloseTrackPicker();
        else if (TrackTop.IsVisible)
            TrackTop.IsVisible = false;
        else if (FriendsPopup.IsVisible)
            FriendsPopup.IsVisible = false;
        else if (Register.IsVisible)
        {
            Login.Reset();
            ShowOnly(Login);
        }
        else if (Friends.IsVisible)
            ShowFriends(false);
        else if (SkinShop.IsVisible)
            ShowLobby();
        else if (Achievements.IsVisible)
            CloseAchievements();
        else
            Close();
    }
}

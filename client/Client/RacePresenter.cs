using RoadFighter.Client.Game;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;
using RoadFighter.Shared.Protocol;

namespace RoadFighter.Client;

/// <summary>
/// Связывает игровое поле с сервером: показывает отсчёт и старт заезда (с seed от сервера), отправляет состояние
/// своей машины и финиш, рисует машину соперника по его состояниям, показывает итоги и чат комнаты поверх игры.
/// </summary>
public sealed class RacePresenter
{
    private readonly ServerConnection _server;
    private readonly GameView _game;
    private IReadOnlyList<RoomPlayerInfo> _players = [];
    private long _humanOpponentId;
    private Track _roomTrack = Track.Suburbs;
    private int _gameRoomId;
    private int _watchRoomId;
    private int _lastSnapshotTick = -1;

    public RacePresenter(ServerConnection server, GameView game, RoomChat chat)
    {
        _server = server;
        _game = game;

        _server.MessageReceived += OnMessage;
        // клиент сообщает только ввод; где машина, финиш и время — решает сервер
        _game.InputsReady += (firstSeq, inputs) => SendRealtime(new PlayerInputMessage(_server.Token, firstSeq, inputs));
        _game.CloseRequested += Close;
        chat.MessageAdded += message => _game.AddChatLine($"{message.SenderLogin}: {message.Text}");
        chat.NoticeShown += text => _game.AddChatLine(text);
    }

    /// <summary>Игровое поле закрыто (после итогов) — лобби стоит обновить: рекорды могли измениться.</summary>
    public event Action? Closed;
    public event Action<string>? WatchUnavailable;

    public void WatchRace(int roomId)
    {
        if (_game.IsVisible || _watchRoomId != 0 || !_server.IsConnected)
            return;

        _watchRoomId = roomId;
        Send(new WatchRaceMessage(_server.Token, roomId));
    }

    public void CancelWatch()
    {
        if (_watchRoomId == 0)
            return;

        var roomId = _watchRoomId;
        _watchRoomId = 0;
        Send(new StopWatchingRaceMessage(_server.Token, roomId));
    }

    /// <summary>Локальная тренировка для одного игрока или двоих за одной клавиатурой.</summary>
    public void StartOffline(Track track = Track.Suburbs, bool solo = false)
    {
        CancelWatch();
        _gameRoomId = 0;
        _game.IsVisible = true;
        _game.StartOffline(track, solo);
    }

    public void Close()
    {
        if (!_game.IsVisible)
            return;
        CancelWatch();
        _gameRoomId = 0;
        _game.Stop();
        _game.IsVisible = false;
        Closed?.Invoke();
    }

    /// <summary>Соединение потеряно: заезд прерывается без итогов.</summary>
    public void Stop()
    {
        _players = [];
        _humanOpponentId = 0;
        _gameRoomId = 0;
        _watchRoomId = 0;
        _roomTrack = Track.Suburbs;
        _game.Stop();
        _game.IsVisible = false;
    }

    private void OnMessage(IMessage message)
    {
        switch (message)
        {
            case RoomStateMessage state:
                _players = state.Players;
                _roomTrack = state.Room.Track;
                if (_game.IsRaceInProgress && state.Room.RoomId == _gameRoomId && _humanOpponentId != 0
                    && state.Players.All(p => p.UserId != _humanOpponentId))
                    _game.SetOpponentLeft();
                break;

            case GameCountdownMessage countdown:
                CancelWatch();
                _gameRoomId = countdown.RoomId;
                ShowCountdown(countdown.Seconds);
                break;

            case RaceStartedMessage started:
                _lastSnapshotTick = -1;
                var myId = _server.Session?.UserId ?? 0;
                if (started.Participants.Any(p => p.UserId == myId))
                {
                    CancelWatch();
                    _gameRoomId = started.RoomId;
                    _humanOpponentId = started.Participants.FirstOrDefault(p => !p.IsBot && p.UserId != myId)?.UserId ?? 0;
                    _game.IsVisible = true;
                    _game.StartRace(started, myId);
                }
                else if (started.RoomId == _watchRoomId)
                {
                    _gameRoomId = started.RoomId;
                    _game.IsVisible = true;
                    _game.StartWatching(started);
                }
                break;

            case RaceSnapshotMessage snapshot when snapshot.RoomId == _gameRoomId:
                // снапшоты приходят по UDP и TCP (при переключении — оба сразу): устаревший по тику не нужен
                if (snapshot.Tick <= _lastSnapshotTick)
                    break;
                _lastSnapshotTick = snapshot.Tick;
                _game.ApplySnapshot(snapshot);
                break;

            case RaceResultsMessage results when results.RoomId == _gameRoomId:
                if (_game.IsVisible)
                    _game.ShowResults(results.Results.Select(result => FormatResult(result, _game.IsWolfChase)).ToList());
                break;

            case RoomLeftMessage left when _game.IsVisible && left.RoomId == _gameRoomId && _watchRoomId == 0:
                Close();
                break;

            case RaceWatchStatusMessage status when status.RoomId == _watchRoomId && !status.Accepted:
                WatchFailed(status.Message);
                break;

            case ErrorMessage error when _watchRoomId != 0 && !_game.IsVisible
                && error.Code is ErrorCode.InvalidToken or ErrorCode.NotAuthenticated:
                WatchFailed(error.Message);
                break;
        }
    }

    private void WatchFailed(string message)
    {
        _watchRoomId = 0;
        Close();
        WatchUnavailable?.Invoke(message);
    }

    private void ShowCountdown(int seconds)
    {
        // соперник — первый другой игрок комнаты (в команде их двое)
        var myId = _server.Session?.UserId;
        var opponent = _players.FirstOrDefault(p => p.UserId != myId);
        _humanOpponentId = opponent?.UserId ?? 0;

        _game.IsVisible = true;
        _game.ShowCountdown(seconds, _server.Session?.Login ?? "Вы", opponent?.Login ?? "Соперник", _roomTrack);
    }

    private static string FormatResult(RaceResultEntry r, bool cooperative) =>
        $"{(cooperative ? "" : $"{r.Place}. ")}{r.Login}   {(r.Finished ? Tracks.FormatTime(r.RaceTimeMs) : "не доехал")}   " +
        (r.CoinsTotal > 0 ? $"монеты {r.CoinsCollected}/{r.CoinsTotal}   " : "") + (r.BolideCaught ? "болид!   " : "")
        + $"+{r.CoinsEarned} на счёт";

    private async void SendRealtime(IMessage message)
    {
        try
        {
            await _server.SendRealtimeAsync(message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            // соединение потеряно — LobbyWindow получит Disconnected и закроет поле
        }
    }

    private async void Send(IMessage message)
    {
        try
        {
            await _server.SendAsync(message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Net.Sockets.SocketException or ObjectDisposedException)
        {
            // соединение потеряно — LobbyWindow получит Disconnected и закроет поле
        }
    }
}

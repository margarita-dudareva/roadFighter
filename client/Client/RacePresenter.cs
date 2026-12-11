using RoadFighter.Client.Game;
using RoadFighter.Client.Network;
using RoadFighter.Shared.Messages;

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

    public RacePresenter(ServerConnection server, GameView game, RoomChat chat)
    {
        _server = server;
        _game = game;

        _server.MessageReceived += OnMessage;
        // клиент сообщает только ввод; где машина, финиш и время — решает сервер
        _game.InputsReady += (firstSeq, inputs) => Send(new PlayerInputMessage(_server.Token, firstSeq, inputs));
        _game.CloseRequested += Close;
        chat.MessageAdded += message => _game.AddChatLine($"{message.SenderLogin}: {message.Text}");
        chat.NoticeShown += text => _game.AddChatLine(text);
    }

    /// <summary>Игровое поле закрыто (после итогов) — лобби стоит обновить: рекорды могли измениться.</summary>
    public event Action? Closed;

    /// <summary>Локальная тренировка для одного игрока или двоих за одной клавиатурой.</summary>
    public void StartOffline(Track track = Track.Suburbs, bool solo = false)
    {
        _game.IsVisible = true;
        _game.StartOffline(track, solo);
    }

    public void Close()
    {
        if (!_game.IsVisible)
            return;
        _game.Stop();
        _game.IsVisible = false;
        Closed?.Invoke();
    }

    /// <summary>Соединение потеряно: заезд прерывается без итогов.</summary>
    public void Stop()
    {
        _players = [];
        _humanOpponentId = 0;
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
                if (_game.IsRaceInProgress && _humanOpponentId != 0 && state.Players.All(p => p.UserId != _humanOpponentId))
                    _game.SetOpponentLeft();
                break;

            case GameCountdownMessage countdown:
                ShowCountdown(countdown.Seconds);
                break;

            case RaceStartedMessage started:
                if (!_game.IsRaceInProgress)
                    ShowCountdown(0); // отсчёт пропустили (например, он нулевой) — всё равно готовим поле
                var myId = _server.Session?.UserId ?? 0;
                _humanOpponentId = started.Participants.FirstOrDefault(p => !p.IsBot && p.UserId != myId)?.UserId ?? 0;
                _game.StartRace(started, myId);
                break;

            case RaceSnapshotMessage snapshot:
                _game.ApplySnapshot(snapshot);
                break;

            case RaceResultsMessage results:
                if (_game.IsVisible)
                    _game.ShowResults(results.Results.Select(FormatResult).ToList());
                break;

            case RoomLeftMessage when _game.IsVisible:
                Close();
                break;
        }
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

    private static string FormatResult(RaceResultEntry r) =>
        $"{r.Place}. {r.Login}   {(r.Finished ? Tracks.FormatTime(r.RaceTimeMs) : "не доехал")}   +{r.CoinsEarned} монет";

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

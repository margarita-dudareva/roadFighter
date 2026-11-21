using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>Состояние своей машины для отправки на сервер.</summary>
public readonly record struct RacerSnapshot(float Distance, float CarX, float Speed, RacerFlags Flags);

/// <summary>
/// Игровое поле: холст 640×360, растянутый на всё окно (с сохранением пропорций 16:9) без сглаживания,
/// чёрные полосы только если окно не 16:9. Слева — своя машина, справа — соперник (его состояние приходит по сети).
/// Управление: стрелки или WASD, Enter — написать в чат комнаты.
/// <para>
/// Сетевой заезд: <see cref="ShowCountdown"/> → <see cref="StartRace"/> (seed от сервера) → <see cref="ShowResults"/>.
/// Поток машин и грязь строятся из seed, а по времени заезда машины едут одинаково у обоих игроков.
/// </para>
/// Локальная тренировка — <see cref="StartOffline"/>: одиночный заезд или двое за одной клавиатурой, R — заново.
/// </summary>
public sealed class GameView : Control
{
    private enum Phase { Idle, Countdown, Racing, Results, Offline }

    /// <summary>Как часто отправлять своё состояние на сервер, с (20 раз в секунду).</summary>
    private const double StateSendInterval = 0.05;
    /// <summary>Сколько секунд после старта висит надпись «СТАРТ!».</summary>
    private const double GoBannerSeconds = 1;
    private const int ChatLinesShown = 5;
    private const double ChatLineSeconds = 12;

    private static readonly IBrush ShadeBrush = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0));
    private static readonly IBrush ChatBrush = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0));

    private readonly HashSet<Key> _pressed = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly RemoteRacer _opponent = new();
    private readonly List<(string Text, double Time)> _chat = new();
    private ScrollingTrack? _track;
    private DecorRenderer? _decor;
    private ObstacleRenderer? _obstacleRenderer;
    private TrafficRenderer? _traffic;
    private RaceWorld? _world;
    private PlayerRace? _me;
    private PlayerRace? _offlineSecond;
    private Phase _phase;
    private Track _offlineTrack;
    private double _countdownEnd;
    private double _raceStart;
    private float _resultsTime;
    private double _lastStateSent;
    private bool _finishReported;
    private string _myName = string.Empty;
    private string _opponentName = string.Empty;
    private bool _opponentLeft;
    private IReadOnlyList<string> _results = [];
    private bool _loopActive;
    private TimeSpan? _lastFrame;

    public GameView()
    {
        Focusable = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        KeyDown += OnKeyDown;
        KeyUp += (_, e) => _pressed.Remove(e.Key);
        LostFocus += (_, _) => _pressed.Clear();
    }

    /// <summary>Своё состояние — пора отправить на сервер (~20 раз в секунду, только во время заезда).</summary>
    public event Action<RacerSnapshot>? LocalStateReady;

    /// <summary>Своя машина пересекла финиш; аргумент — очки за заезд.</summary>
    public event Action<int>? LocalFinished;

    /// <summary>Нажат Enter во время заезда — открыть строку ввода чата.</summary>
    public event Action? ChatInputRequested;

    /// <summary>Игрок закрывает поле: после итогов (Enter/Esc) или в офлайн-режиме (Esc).</summary>
    public event Action? CloseRequested;

    /// <summary>Идёт отсчёт или заезд — уйти с поля нельзя.</summary>
    public bool IsRaceInProgress => _phase is Phase.Countdown or Phase.Racing;

    private double Now => _clock.Elapsed.TotalSeconds;

    /// <summary>Сервер начал отсчёт: обе машины на старте, ехать пока нельзя.</summary>
    public void ShowCountdown(int seconds, string myName, string opponentName, Track track = Track.Suburbs)
    {
        _myName = myName;
        _opponentName = opponentName;
        _opponentLeft = false;
        NewRace(TrackProfiles.Create(track, seed: 12345));
        _countdownEnd = Now + seconds;
        _phase = Phase.Countdown;
        Begin();
    }

    /// <summary>Старт заезда. Трасса строится из <paramref name="seed"/> — он одинаковый у всех игроков комнаты.</summary>
    public void StartRace(int seed, Track track = Track.Suburbs)
    {
        NewRace(TrackProfiles.Create(track, seed));
        _raceStart = Now;
        _lastStateSent = 0;
        _finishReported = false;
        _phase = Phase.Racing;
        Begin();
    }

    public void ApplyOpponent(OpponentStateMessage state)
    {
        if (_phase == Phase.Racing)
            _opponent.Apply(state.Distance, state.CarX, state.Speed, state.Flags);
    }

    public void SetOpponentLeft() => _opponentLeft = true;

    /// <summary>Итоги заезда поверх поля; Enter или Esc — закрыть.</summary>
    public void ShowResults(IReadOnlyList<string> lines)
    {
        _results = lines;
        _resultsTime = (float)(Now - _raceStart); // поток машин замирает вместе с машинами игроков
        _phase = Phase.Results;
        InvalidateVisual();
    }

    /// <summary>Локальный заезд для одного игрока или двоих.</summary>
    public void StartOffline(Track track = Track.Suburbs, bool solo = false)
    {
        _offlineTrack = track;
        _myName = solo ? "Тренировка" : "Игрок 1 (стрелки)";
        _opponentName = "Игрок 2 (WASD)";
        _opponentLeft = false;
        NewRace(TrackProfiles.Create(track, Environment.TickCount));
        if (!solo)
            _offlineSecond = new PlayerRace(_world!, _me!.ObstaclePositions.Obstacles);
        _raceStart = Now;
        _phase = Phase.Offline;
        Begin();
    }

    public void Stop()
    {
        _phase = Phase.Idle;
        _results = [];
        _chat.Clear();
    }

    /// <summary>Строка чата комнаты поверх поля (последние несколько строк, старые исчезают сами).</summary>
    public void AddChatLine(string text)
    {
        _chat.Add((text, Now));
        if (_chat.Count > ChatLinesShown)
            _chat.RemoveAt(0);
        InvalidateVisual();
    }

    private void NewRace(TrackConfig config)
    {
        if (_world?.Config.Theme != config.Theme)
        {
            _track = new ScrollingTrack(config);
            _traffic = new TrafficRenderer(config);
            _obstacleRenderer = new ObstacleRenderer(config);
            _decor = new DecorRenderer(config);
        }
        else
        {
            _decor!.Reset(config);
        }

        _world = _traffic!.CreateWorld(config);
        var obstacles = ObstacleSpawner.Generate(config, _obstacleRenderer!.Sprites, config.Seed);
        _me = new PlayerRace(_world, obstacles);
        _offlineSecond = null;
        _opponent.Reset(obstacles, config.PlayerStartX);
        _results = [];
    }

    private void Begin()
    {
        Focus();
        InvalidateVisual();
        if (_loopActive || TopLevel.GetTopLevel(this) is not { } top)
            return;
        _loopActive = true;
        _lastFrame = null;
        top.RequestAnimationFrame(Tick);
    }

    private void Tick(TimeSpan now)
    {
        if (!IsVisible || _phase == Phase.Idle || TopLevel.GetTopLevel(this) is not { } top)
        {
            _loopActive = false;
            return;
        }

        var dt = _lastFrame is { } last ? (float)Math.Clamp((now - last).TotalSeconds, 0, 0.05) : 0f;
        _lastFrame = now;
        var time = (float)(Now - _raceStart);

        switch (_phase)
        {
            case Phase.Racing:
                _me!.Update(dt, ReadSoloInput(), time);
                _opponent.Update(dt);
                if (Now - _lastStateSent >= StateSendInterval)
                {
                    _lastStateSent = Now;
                    LocalStateReady?.Invoke(new RacerSnapshot(_me.Distance, _me.CarX, _me.Speed, _me.Flags));
                }
                if (_me.Finished && !_finishReported)
                {
                    _finishReported = true;
                    LocalFinished?.Invoke(_me.Score);
                }
                break;

            case Phase.Offline:
                var input = _offlineSecond is null ? ReadSoloInput() : ReadInput(Key.Up, Key.Down, Key.Left, Key.Right);
                _me!.Update(dt, input, time);
                _offlineSecond?.Update(dt, ReadInput(Key.W, Key.S, Key.A, Key.D), time);
                break;
        }

        InvalidateVisual();
        top.RequestAnimationFrame(Tick);
    }

    private RaceInput ReadSoloInput() => ReadInput(Key.Up, Key.Down, Key.Left, Key.Right, Key.W, Key.S, Key.A, Key.D);

    private RaceInput ReadInput(params Key[] keys)
    {
        // keys — группы по 4: вверх, вниз, влево, вправо
        bool up = false, down = false, left = false, right = false;
        for (var i = 0; i + 3 < keys.Length; i += 4)
        {
            up |= _pressed.Contains(keys[i]);
            down |= _pressed.Contains(keys[i + 1]);
            left |= _pressed.Contains(keys[i + 2]);
            right |= _pressed.Contains(keys[i + 3]);
        }
        return new RaceInput(up, down, (right ? 1 : 0) - (left ? 1 : 0));
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.R when _phase == Phase.Offline:
                StartOffline(_offlineTrack, solo: _offlineSecond is null);
                break;
            case Key.Enter when _phase == Phase.Results:
            case Key.Escape when _phase is Phase.Results or Phase.Offline:
                CloseRequested?.Invoke();
                break;
            case Key.Enter when IsRaceInProgress:
                _pressed.Clear();
                ChatInputRequested?.Invoke();
                break;
            default:
                _pressed.Add(e.Key);
                return;
        }
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (_world is null || _me is null)
            return;

        // Масштаб подбирается под одну или две половины с сохранением пропорций.
        var solo = _phase == Phase.Offline && _offlineSecond is null;
        var screenWidth = solo ? TrackConfig.HalfWidth : TrackConfig.ScreenWidth;
        var scale = Math.Min(Bounds.Width / screenWidth, Bounds.Height / TrackConfig.ScreenHeight);
        var x = (Bounds.Width - screenWidth * scale) / 2;
        var y = (Bounds.Height - TrackConfig.ScreenHeight * scale) / 2;
        var time = _phase switch
        {
            Phase.Racing or Phase.Offline => (float)(Now - _raceStart),
            Phase.Results => _resultsTime,
            _ => 0f,
        };

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
        using (context.PushClip(new Rect(0, 0, screenWidth, TrackConfig.ScreenHeight)))
        {
            DrawHalf(context, 0, _me, _myName, time);
            if (!solo)
            {
                DrawHalf(context, TrackConfig.HalfWidth, (IRacerView?)_offlineSecond ?? _opponent, _opponentName, time);
                context.FillRectangle(Brushes.Black, new Rect(TrackConfig.HalfWidth - 1, 0, 2, TrackConfig.ScreenHeight));
            }

            if (_opponentLeft && _phase != Phase.Results)
                DrawText(context, "Соперник вышел", TrackConfig.HalfWidth * 1.5, 150, 16, Brushes.White, centered: true);

            DrawBanner(context);
            DrawChat(context);
            if (_phase == Phase.Results)
                DrawResults(context);
        }
    }

    /// <summary>Рисует дорогу, декор, препятствия, поток машин, машину игрока и HUD.</summary>
    private void DrawHalf(DrawingContext context, int offsetX, IRacerView racer, string name, float time)
    {
        using var _ = context.PushClip(new Rect(offsetX, 0, TrackConfig.HalfWidth, TrackConfig.ScreenHeight));
        _track!.Draw(context, offsetX, racer.Distance, racer.Speed);
        _traffic!.DrawMud(context, offsetX, racer.Distance, _world!);
        _decor!.Draw(context, offsetX, racer.Distance);
        var own = racer as PlayerRace;
        _obstacleRenderer!.Draw(context, offsetX, racer.Distance, own?.ObstaclePositions ?? _opponent.ObstaclePositions);
        _traffic.DrawTraffic(context, offsetX, racer.Distance, _world!, time);
        _traffic.DrawPlayer(context, offsetX, racer, Now);

        // своё время — точное (PlayerRace), у соперника — общее время заезда
        var status = racer.Flags.HasFlag(RacerFlags.Finished)
            ? own is not null ? $"ФИНИШ {own.RaceTime:F2} c" : "ФИНИШ"
            : $"{racer.Speed / PlayerRace.MaxSpeed * 100:F0}%  {own?.RaceTime ?? time:F1} c";
        DrawText(context, name, offsetX + 6, 4, 12, Brushes.White);
        DrawText(context, status, offsetX + 6, 20, 14, Brushes.White);
    }

    /// <summary>Отсчёт «3, 2, 1» до старта и «СТАРТ!» в первую секунду заезда.</summary>
    private void DrawBanner(DrawingContext context)
    {
        string? text = null;
        if (_phase == Phase.Countdown)
            text = Math.Max(1, (int)Math.Ceiling(_countdownEnd - Now)).ToString(CultureInfo.InvariantCulture);
        else if (_phase == Phase.Racing && Now - _raceStart < GoBannerSeconds)
            text = "СТАРТ!";

        if (text is not null)
            DrawText(context, text, TrackConfig.ScreenWidth / 2.0, 120, 48, Brushes.Gold, centered: true);
    }

    private void DrawChat(DrawingContext context)
    {
        _chat.RemoveAll(line => Now - line.Time > ChatLineSeconds);
        // снизу оставляем место под строку ввода чата (она поверх поля, в LobbyWindow)
        var y = TrackConfig.ScreenHeight - 22 - _chat.Count * 11;
        foreach (var (text, _) in _chat)
        {
            var formatted = Format(text, 9, Brushes.White);
            context.FillRectangle(ChatBrush, new Rect(2, y - 1, formatted.Width + 6, 11));
            context.DrawText(formatted, new Point(5, y));
            y += 11;
        }
    }

    private void DrawResults(DrawingContext context)
    {
        const double width = 300, lineHeight = 18;
        var height = 50 + _results.Count * lineHeight;
        var left = (TrackConfig.ScreenWidth - width) / 2;
        var top = (TrackConfig.ScreenHeight - height) / 2;
        context.FillRectangle(ShadeBrush, new Rect(left, top, width, height));

        DrawText(context, "Итоги заезда", TrackConfig.ScreenWidth / 2.0, top + 6, 16, Brushes.Gold, centered: true);
        for (var i = 0; i < _results.Count; i++)
            DrawText(context, _results[i], left + 14, top + 30 + i * lineHeight, 12, Brushes.White);
        DrawText(context, "Enter — в лобби", TrackConfig.ScreenWidth / 2.0, top + height - 18, 10, Brushes.LightGray, centered: true);
    }

    private static void DrawText(DrawingContext context, string text, double x, double y, double size, IBrush brush, bool centered = false)
    {
        var formatted = Format(text, size, brush);
        context.DrawText(formatted, new Point(centered ? x - formatted.Width / 2 : x, y));
    }

    private static FormattedText Format(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
}

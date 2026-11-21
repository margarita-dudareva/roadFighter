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
/// Без сервера (RF_DEMO=1) — <see cref="StartOffline"/>: двое за одной клавиатурой (стрелки и WASD), R — заново.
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
    private TrackConfig _config = new();
    private ScrollingTrack? _track;
    private DecorRenderer? _decor;
<<<<<<< HEAD
    private ObstacleRenderer? _obstacleRenderer;
=======
    private TrafficRenderer? _traffic;
    private RaceWorld? _world;
    private PlayerRace? _me;
    private PlayerRace? _offlineSecond;
    private Phase _phase;
    private double _countdownEnd;
    private double _raceStart;
    private float _resultsTime;
    private double _lastStateSent;
    private bool _finishReported;
    private string _myName = string.Empty;
    private string _opponentName = string.Empty;
    private bool _opponentLeft;
    private IReadOnlyList<string> _results = [];
>>>>>>> a7ce16399bed5807de415fb73106bfdfcbdeda00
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
    public void ShowCountdown(int seconds, string myName, string opponentName)
    {
<<<<<<< HEAD
        _track ??= new ScrollingTrack(_config);
        _decor ??= new DecorRenderer(_config);
        _obstacleRenderer ??= new ObstacleRenderer(_config);
        var obstacles = ObstacleSpawner.Generate(_config, _obstacleRenderer.Sprites, Random.Shared.Next());
        foreach (var player in _players)
            player.Reset(obstacles);
        Focus();
        InvalidateVisual();
        StartLoop();
=======
        _myName = myName;
        _opponentName = opponentName;
        _opponentLeft = false;
        NewRace(new TrackConfig());
        _countdownEnd = Now + seconds;
        _phase = Phase.Countdown;
        Begin();
>>>>>>> a7ce16399bed5807de415fb73106bfdfcbdeda00
    }

    /// <summary>Старт заезда. Трасса строится из <paramref name="seed"/> — он одинаковый у всех игроков комнаты.</summary>
    public void StartRace(int seed)
    {
        NewRace(new TrackConfig { Seed = seed });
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

    /// <summary>Офлайн-тренировка без сервера: двое за одной клавиатурой.</summary>
    public void StartOffline()
    {
        _myName = "Игрок 1 (стрелки)";
        _opponentName = "Игрок 2 (WASD)";
        _opponentLeft = false;
        NewRace(new TrackConfig { Seed = Environment.TickCount });
        _offlineSecond = new PlayerRace(_world!);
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
        _config = config;
        _track ??= new ScrollingTrack(config);
        _traffic ??= new TrafficRenderer(config);
        if (_decor is null)
            _decor = new DecorRenderer(config);
        else
            _decor.Reset(config);

        _world = _traffic.CreateWorld(config);
        _me = new PlayerRace(_world);
        _offlineSecond = null;
        _opponent.Reset();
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
                // своя машина — и на стрелках, и на WASD
                _me!.Update(dt, ReadInput(Key.Up, Key.Down, Key.Left, Key.Right, Key.W, Key.S, Key.A, Key.D), time);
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
                _me!.Update(dt, ReadInput(Key.Up, Key.Down, Key.Left, Key.Right), time);
                _offlineSecond!.Update(dt, ReadInput(Key.W, Key.S, Key.A, Key.D), time);
                break;
        }

        InvalidateVisual();
        top.RequestAnimationFrame(Tick);
    }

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
                StartOffline();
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

        // Масштаб подбирается под окно (может быть дробным), пропорции 16:9 сохраняются:
        // в окне 16:9 картинка занимает весь экран, иначе остаются чёрные полосы.
        var scale = Math.Min(Bounds.Width / TrackConfig.ScreenWidth, Bounds.Height / TrackConfig.ScreenHeight);
        var x = (Bounds.Width - TrackConfig.ScreenWidth * scale) / 2;
        var y = (Bounds.Height - TrackConfig.ScreenHeight * scale) / 2;
        var time = _phase switch
        {
            Phase.Racing or Phase.Offline => (float)(Now - _raceStart),
            Phase.Results => _resultsTime,
            _ => 0f,
        };

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
        using (context.PushClip(new Rect(0, 0, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight)))
        {
            DrawHalf(context, 0, _me, _myName, time);
            DrawHalf(context, TrackConfig.HalfWidth, (IRacerView?)_offlineSecond ?? _opponent, _opponentName, time);
            context.FillRectangle(Brushes.Black, new Rect(TrackConfig.HalfWidth - 1, 0, 2, TrackConfig.ScreenHeight));

            if (_opponentLeft && _phase != Phase.Results)
                DrawText(context, "Соперник вышел", TrackConfig.HalfWidth * 1.5, 150, 16, Brushes.White, centered: true);

            DrawBanner(context);
            DrawChat(context);
            if (_phase == Phase.Results)
                DrawResults(context);
        }
    }

<<<<<<< HEAD
    /// <summary>Рисует дорогу, декор, препятствия, машину и HUD на половине игрока.</summary>
    private void DrawHalf(DrawingContext context, int offsetX, PlayerRace player, IBrush carBrush)
    {
        using var _ = context.PushClip(new Rect(offsetX, 0, TrackConfig.HalfWidth, TrackConfig.ScreenHeight));
        _track!.Draw(context, offsetX, player.Distance);
        _decor!.Draw(context, offsetX, player.Distance);
        _obstacleRenderer!.Draw(context, offsetX, player);
=======
    /// <summary>Одна половина экрана: снизу вверх — дорога → грязь → декор → поток машин → машина игрока → HUD.</summary>
    private void DrawHalf(DrawingContext context, int offsetX, IRacerView racer, string name, float time)
    {
        using var _ = context.PushClip(new Rect(offsetX, 0, TrackConfig.HalfWidth, TrackConfig.ScreenHeight));
        _track!.Draw(context, offsetX, racer.Distance);
        _traffic!.DrawMud(context, offsetX, racer.Distance, _world!);
        _decor!.Draw(context, offsetX, racer.Distance);
        _traffic.DrawTraffic(context, offsetX, racer.Distance, _world!, time);
        _traffic.DrawPlayer(context, offsetX, racer, Now);
>>>>>>> a7ce16399bed5807de415fb73106bfdfcbdeda00

        // своё время — точное (PlayerRace), у соперника — общее время заезда
        var own = racer as PlayerRace;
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

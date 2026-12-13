using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>
/// Игровое поле: холст 640×360, растянутый на всё окно (с сохранением пропорций 16:9) без сглаживания,
/// чёрные полосы только если окно не 16:9. Слева — своя машина, справа — соперник или бот.
/// Управление: стрелки или WASD, Enter — написать в чат комнаты.
/// <para>
/// Сетевой заезд: <see cref="ShowCountdown"/> → <see cref="StartRace"/> → снапшоты (<see cref="ApplySnapshot"/>) →
/// <see cref="ShowResults"/>. Сервер — источник истины: клиент только шлёт ввод (<see cref="InputsReady"/>) и, чтобы
/// управление откликалось сразу, предсказывает свою машину той же физикой из Shared, сверяясь со снапшотами.
/// Симуляция идёт фиксированным тиком <see cref="RaceRules.TickRate"/> раз в секунду, как на сервере.
/// </para>
/// Локальная тренировка — <see cref="StartOffline"/>: одиночный заезд или двое за одной клавиатурой, R — заново.
/// </summary>
public sealed class GameView : Control
{
    private enum Phase { Idle, Countdown, Racing, Watching, Results, Offline }

    /// <summary>Сколько последних вводов класть в каждый пакет (повтор на случай потерь).</summary>
    private const int InputsPerPacket = 3;
    /// <summary>Насколько клиент может убежать вперёд сервера, тиков (дальше — придерживаем).</summary>
    private const int MaxTicksAhead = 15;
    /// <summary>Сколько секунд после старта висит надпись «СТАРТ!».</summary>
    private const double GoBannerSeconds = 1;
    private const int ChatLinesShown = 5;
    private const double ChatLineSeconds = 12;
    // На спидометре базовые 360 пикселей в секунду соответствуют 240 км/ч.
    private const float KilometersPerHourPerPixelPerSecond = 2f / 3f;

    private static readonly IBrush ShadeBrush = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0));
    private static readonly IBrush ChatBrush = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0));
    private static readonly IBrush ProgressTrackBrush = new SolidColorBrush(Color.FromArgb(76, 255, 255, 255));

    private readonly HashSet<Key> _pressed = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<(string Text, double Time)> _chat = new();
    private ScrollingTrack? _track;
    private DecorRenderer? _decor;
    private ObstacleRenderer? _obstacleRenderer;
    private TrafficRenderer? _traffic;
    private TrackConfig? _config;
    private RaceWorld? _world;
    private PredictedRacer? _me;
    private PredictedRacer? _offlineSecond;
    private RemoteRacer? _opponent;
    private (RaceParticipantInfo Participant, RemoteRacer View)[] _observedRacers = [];
    private long _myUserId;
    private long _opponentId;
    private Phase _phase;
    private Track _offlineTrack;
    private double _countdownEnd;
    private double _raceStart;
    private int _tick;
    private int _serverTick;
    private double _accumulator;
    private string _myName = string.Empty;
    private string _opponentName = string.Empty;
    private byte _myRaceSkin;
    private byte _opponentRaceSkin;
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

    /// <summary>Пора отправить ввод на сервер (каждый тик заезда): номер первого ввода и сами вводы.</summary>
    public event Action<int, byte[]>? InputsReady;

    /// <summary>Нажат Enter во время заезда — открыть строку ввода чата.</summary>
    public event Action? ChatInputRequested;

    /// <summary>Игрок закрывает поле: после итогов (Enter/Esc) или в офлайн-режиме (Esc).</summary>
    public event Action? CloseRequested;

    /// <summary>Идёт отсчёт или заезд — уйти с поля нельзя.</summary>
    public bool IsRaceInProgress => _phase is Phase.Countdown or Phase.Racing;
    public byte EquippedSkin { get; set; } = CarSkins.Starter;

    private double Now => _clock.Elapsed.TotalSeconds;

    /// <summary>Время заезда для потока машин: тик симуляции плюс доля до следующего (для плавности).</summary>
    private float WorldTime => (float)((_tick + _accumulator / RaceRules.TickSeconds) * RaceRules.TickSeconds);

    /// <summary>Сервер начал отсчёт: машины на старте, ехать пока нельзя.</summary>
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

    /// <summary>Старт заезда: трасса из seed и длины от сервера, участники — тоже от сервера (среди них может быть бот).</summary>
    public void StartRace(RaceStartedMessage started, long myUserId)
    {
        _myUserId = myUserId;
        _opponentLeft = false;
        var me = started.Participants.FirstOrDefault(p => p.UserId == myUserId);
        var opponent = started.Participants.FirstOrDefault(p => p.UserId != myUserId);
        _opponentId = opponent?.UserId ?? 0;
        if (me is not null)
            _myName = me.Login;
        if (opponent is not null)
            _opponentName = opponent.Login;

        NewRace(TrackProfiles.Create(started.Track, started.Seed, started.TrackPieces),
            me?.Stats ?? CarStats.Base, me?.SkinNumber, opponent?.SkinNumber ?? CarSkins.Starter);
        _raceStart = Now;
        _phase = Phase.Racing;
        Begin();
    }

    /// <summary>Снапшот сервера: своя машина сверяется с предсказанием, соперник — подтягивается к присланному.</summary>
    public void ApplySnapshot(RaceSnapshotMessage snapshot)
    {
        if (_phase == Phase.Watching)
        {
            _tick = snapshot.Tick;
            _accumulator = 0;
            foreach (var racer in snapshot.Racers)
            {
                foreach (var (participant, view) in _observedRacers)
                    if (participant.UserId == racer.UserId)
                        view.Apply(racer.State);
            }
            return;
        }

        if (_phase != Phase.Racing || _me is null)
            return;

        // клиент должен идти чуть впереди сервера: отстал — догоняем
        if (_tick < snapshot.Tick)
            _tick = snapshot.Tick;

        foreach (var racer in snapshot.Racers)
        {
            if (racer.UserId == _myUserId)
                _me.Reconcile(racer);
            else if (racer.UserId == _opponentId)
                _opponent?.Apply(racer.State);
        }
        _serverTick = snapshot.Tick;
    }

    public void StartWatching(RaceStartedMessage started)
    {
        LoadTrack(TrackProfiles.Create(started.Track, started.Seed, started.TrackPieces));
        _me = null;
        _opponent = null;
        _offlineSecond = null;
        _chat.Clear();
        _observedRacers = started.Participants.Select(participant =>
        {
            _traffic!.PrepareSkin(participant.SkinNumber);
            return (participant, new RemoteRacer(_world!));
        }).ToArray();
        _phase = Phase.Watching;
        Begin();
    }

    public void SetOpponentLeft() => _opponentLeft = true;

    /// <summary>Итоги заезда поверх поля; Enter или Esc — закрыть.</summary>
    public void ShowResults(IReadOnlyList<string> lines)
    {
        _results = lines;
        _phase = Phase.Results;
        InvalidateVisual();
    }

    /// <summary>Локальный заезд для одного игрока или двоих (без сервера — физика та же, из Shared).</summary>
    public void StartOffline(Track track = Track.Suburbs, bool solo = false)
    {
        _offlineTrack = track;
        _myName = solo ? "Тренировка" : "Игрок 1 (стрелки)";
        _opponentName = "Игрок 2 (WASD)";
        _opponentLeft = false;
        NewRace(TrackProfiles.Create(track, Environment.TickCount));
        if (!solo)
            _offlineSecond = new PredictedRacer(_world!, CarStats.Base);
        _raceStart = Now;
        _phase = Phase.Offline;
        Begin();
    }

    public void Stop()
    {
        _phase = Phase.Idle;
        _results = [];
        _observedRacers = [];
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

    private void NewRace(TrackConfig config, CarStats? myStats = null,
        byte? mySkin = null, byte opponentSkin = CarSkins.Starter)
    {
        LoadTrack(config);
        _myRaceSkin = CarSkins.OrStarter(mySkin ?? EquippedSkin);
        _opponentRaceSkin = CarSkins.OrStarter(opponentSkin);
        _traffic!.PrepareSkin(_myRaceSkin);
        _traffic.PrepareSkin(_opponentRaceSkin);
        _me = new PredictedRacer(_world!, myStats ?? CarStats.Base);
        _opponent = new RemoteRacer(_world!);
        _offlineSecond = null;
    }

    private void LoadTrack(TrackConfig config)
    {
        if (_config?.Theme != config.Theme)
        {
            _track = new ScrollingTrack(config);
            _traffic = new TrafficRenderer(config);
            _obstacleRenderer = new ObstacleRenderer(config);
            _decor = new DecorRenderer(config);
        }
        else
        {
            _track!.Reset(config);
            _decor!.Reset(config);
        }

        _config = config;
        _world = new RaceWorld(config.Layout, config.Seed);
        _observedRacers = [];
        _tick = 0;
        _serverTick = 0;
        _accumulator = 0;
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

        var dt = _lastFrame is { } last ? Math.Clamp((now - last).TotalSeconds, 0, 0.25) : 0;
        _lastFrame = now;

        if (_phase is Phase.Racing or Phase.Offline)
        {
            // фиксированный шаг, как на сервере: за кадр — столько тиков, сколько накопилось времени
            _accumulator += dt;
            while (_accumulator >= RaceRules.TickSeconds)
            {
                _accumulator -= RaceRules.TickSeconds;
                if (_phase == Phase.Racing && _tick - _serverTick > MaxTicksAhead && _serverTick > 0)
                    continue; // слишком убежали вперёд сервера — ждём его
                SimulateTick();
            }

            var alpha = (float)(_accumulator / RaceRules.TickSeconds);
            _me?.SetFrameAlpha(alpha);
            _offlineSecond?.SetFrameAlpha(alpha);
            _opponent?.Update((float)dt);
        }
        else if (_phase == Phase.Watching)
        {
            _accumulator = Math.Min(_accumulator + dt, RaceRules.TickSeconds);
            foreach (var (_, view) in _observedRacers)
                view.Update((float)dt);
        }

        InvalidateVisual();
        top.RequestAnimationFrame(Tick);
    }

    private void SimulateTick()
    {
        var time = _tick * RaceRules.TickSeconds;
        if (_phase == Phase.Racing)
        {
            _me!.Step(ReadSoloInput(), time);
            var (firstSeq, inputs) = _me.RecentInputs(InputsPerPacket);
            InputsReady?.Invoke(firstSeq, inputs);
        }
        else
        {
            var input = _offlineSecond is null ? ReadSoloInput() : ReadInput(Key.Up, Key.Down, Key.Left, Key.Right);
            _me!.Step(input, time);
            _offlineSecond?.Step(ReadInput(Key.W, Key.S, Key.A, Key.D), time);
        }
        _tick++;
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
            case Key.Escape when _phase is Phase.Results or Phase.Offline or Phase.Watching:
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
        if (_observedRacers.Length > 0)
        {
            DrawObservedRace(context);
            return;
        }
        if (_world is null || _me is null)
            return;

        // Масштаб подбирается под одну или две половины с сохранением пропорций.
        var solo = _phase == Phase.Offline && _offlineSecond is null;
        var screenWidth = solo ? TrackConfig.HalfWidth : TrackConfig.ScreenWidth;
        var scale = Math.Min(Bounds.Width / screenWidth, Bounds.Height / TrackConfig.ScreenHeight);
        var x = (Bounds.Width - screenWidth * scale) / 2;
        var y = (Bounds.Height - TrackConfig.ScreenHeight * scale) / 2;
        var time = WorldTime;

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
        using (context.PushClip(new Rect(0, 0, screenWidth, TrackConfig.ScreenHeight)))
        {
            DrawHalf(context, 0, _me, _myName, time, _myRaceSkin);
            if (!solo)
            {
                DrawHalf(context, TrackConfig.HalfWidth, (IRacerView?)_offlineSecond ?? _opponent!, _opponentName, time, _opponentRaceSkin);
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

    private void DrawObservedRace(DrawingContext context)
    {
        var columns = Math.Min(2, _observedRacers.Length);
        var rows = (_observedRacers.Length + columns - 1) / columns;
        var width = columns * TrackConfig.HalfWidth;
        var height = rows * TrackConfig.ScreenHeight;
        var scale = Math.Min(Bounds.Width / width, Bounds.Height / height);
        var x = (Bounds.Width - width * scale) / 2;
        var y = (Bounds.Height - height * scale) / 2;
        using var field = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
        for (var i = 0; i < _observedRacers.Length; i++)
        {
            var (participant, view) = _observedRacers[i];
            var offsetX = i % columns * TrackConfig.HalfWidth;
            var offsetY = i / columns * TrackConfig.ScreenHeight;
            using var row = context.PushTransform(Matrix.CreateTranslation(0, offsetY));
            DrawHalf(context, offsetX, view, participant.Login, WorldTime, participant.SkinNumber);
            context.FillRectangle(Brushes.Black, new Rect(offsetX, 0, 1, TrackConfig.ScreenHeight));
            context.FillRectangle(Brushes.Black, new Rect(offsetX, 0, TrackConfig.HalfWidth, 1));
        }

        if (_phase == Phase.Results)
        {
            DrawResults(context, width, height, "Enter — к списку игр");
        }
        else
        {
            const string text = "Наблюдение · Esc — выйти";
            var label = Format(text, 11, Brushes.White);
            var left = (width - label.Width) / 2;
            context.FillRectangle(ShadeBrush, new Rect(left - 7, height - 23, label.Width + 14, 19), 3);
            context.DrawText(label, new Point(left, height - 20));
        }
    }

    /// <summary>Рисует дорогу, препятствия, машины и данные заезда.</summary>
    private void DrawHalf(DrawingContext context, int offsetX, IRacerView racer, string name, float time, byte skin)
    {
        using var _ = context.PushClip(new Rect(offsetX, 0, TrackConfig.HalfWidth, TrackConfig.ScreenHeight));
        _track!.Draw(context, offsetX, racer.Distance, racer.Speed);
        _traffic!.DrawMud(context, offsetX, racer.Distance, _world!);
        _decor!.Draw(context, offsetX, racer.Distance, time);
        _obstacleRenderer!.Draw(context, offsetX, racer.Distance, _world!.Obstacles, racer.ObstacleX);
        _traffic.DrawTraffic(context, offsetX, racer.Distance, _world, time);
        _traffic.DrawPlayer(context, offsetX, racer.CarX, racer.Flags, Now, skin);

        DrawRaceHud(context, offsetX, racer, name, _world.Layout);
    }

    private static void DrawRaceHud(DrawingContext context, int offsetX, IRacerView racer, string name, TrackLayout layout)
    {
        const int maxPanelWidth = 104, panelHeight = 72, padding = 6, top = 6;
        const int leftMargin = 6, roadGap = 4;
        var panelWidth = Math.Min(maxPanelWidth, layout.RoadLeft - leftMargin - roadGap);
        var barWidth = panelWidth - 2 * padding;
        if (barWidth <= 0)
            return;

        var left = offsetX + leftMargin;
        var x = left + padding;
        var panel = new Rect(left, top, panelWidth, panelHeight);
        context.FillRectangle(ShadeBrush, panel, 4);
        using var clip = context.PushClip(panel);

        var playerName = Format(name, 12, Brushes.White);
        playerName.MaxTextWidth = barWidth;
        playerName.MaxLineCount = 1;
        playerName.Trimming = TextTrimming.CharacterEllipsis;
        context.DrawText(playerName, new Point(x, top + 5));

        var speed = racer.Speed * KilometersPerHourPerPixelPerSecond;
        DrawText(context, $"{speed:F0} км/ч", x, top + 21, 14, Brushes.White);

        var finished = racer.Flags.HasFlag(RacerFlags.Finished);
        var progress = finished ? 1f : Math.Clamp(
            (racer.Distance - RaceRules.StartDistance) / (layout.FinishDistance - RaceRules.StartDistance), 0f, 1f);
        var bar = new Rect(x, top + 43, barWidth, 5);
        context.FillRectangle(ProgressTrackBrush, bar, 2);
        if (progress > 0)
            context.FillRectangle(Brushes.Gold, bar.WithWidth(bar.Width * progress), 2);

        var time = Tracks.FormatTime((int)Math.Round(racer.RaceTime * 1000));
        DrawText(context, $"{(finished ? "Финиш" : "Время")} {time}", x, top + 53, 11, Brushes.White);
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

    private void DrawResults(DrawingContext context, int screenWidth = TrackConfig.ScreenWidth,
        int screenHeight = TrackConfig.ScreenHeight, string exitHint = "Enter — в лобби")
    {
        const double width = 300, lineHeight = 18;
        var height = 50 + _results.Count * lineHeight;
        var left = (screenWidth - width) / 2;
        var top = (screenHeight - height) / 2;
        context.FillRectangle(ShadeBrush, new Rect(left, top, width, height));

        DrawText(context, "Итоги заезда", screenWidth / 2.0, top + 6, 16, Brushes.Gold, centered: true);
        for (var i = 0; i < _results.Count; i++)
            DrawText(context, _results[i], left + 14, top + 30 + i * lineHeight, 12, Brushes.White);
        DrawText(context, exitHint, screenWidth / 2.0, top + height - 18, 10, Brushes.LightGray, centered: true);
    }

    private static void DrawText(DrawingContext context, string text, double x, double y, double size, IBrush brush, bool centered = false)
    {
        var formatted = Format(text, size, brush);
        context.DrawText(formatted, new Point(centered ? x - formatted.Width / 2 : x, y));
    }

    private static FormattedText Format(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
}

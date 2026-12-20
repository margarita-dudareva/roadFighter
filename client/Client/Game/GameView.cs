using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Client.Audio;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>
/// Игровое поле: холст 640×360, растянутый на всё окно (с сохранением пропорций 16:9) без сглаживания,
/// чёрные полосы только если окно не 16:9. Слева — своя машина, справа — соперник или бот.
/// Управление: стрелки или WASD, Пробел — передача, Enter — написать в чат комнаты, M — звук, N — музыка.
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
    private static readonly IBrush ChaseSidebarBrush = new SolidColorBrush(Color.Parse("#201828"));
    private static readonly IBrush RamWarningBrush = new SolidColorBrush(Color.Parse("#E03A2E"));
    private static readonly IBrush ResultsPanelBrush = new SolidColorBrush(Color.FromArgb(225, 20, 11, 32));
    private static readonly IBrush ResultsStripeBrush = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
    private static readonly IBrush MyResultBrush = new SolidColorBrush(Color.Parse("#B4E6A7"));
    private static readonly IPen ResultsBorderPen = new Pen(new SolidColorBrush(Color.Parse("#F5B642")), 1);
    private const double ResultsAppearSeconds = 0.3;
    private const double ChatFadeSeconds = 1.5;
    /// <summary>Сколько секунд после старта видна подсказка по управлению (последнюю секунду гаснет).</summary>
    private const double ControlsHintSeconds = 4;

    private readonly HashSet<Key> _pressed = [];
    // Передачи переключаются нажатием, а не удержанием: false — вторая (высокая), true — первая.
    private bool _lowGear;
    private bool _secondLowGear;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<(string Text, double Time)> _chat = [];
    private readonly Lazy<CoinRenderer> _coinRenderer = new(() => new CoinRenderer());
    private readonly Lazy<EffectsRenderer> _effects;
    private readonly Lazy<(Bitmap Wasd, Bitmap Arrows)> _keyIcons = new(() => (
        SpriteLoader.LoadScaled("avares://RoadFighter.Client/Assets/Ui/keys_wasd.png", new PixelSize(128, 128)),
        SpriteLoader.LoadScaled("avares://RoadFighter.Client/Assets/Ui/keys_arrows.png", new PixelSize(128, 128))));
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
    private WolfChaseCourse? _chaseCourse;
    private WolfChaseState? _chaseState;
    private bool _hasChaseSnapshot;
    private float _renderedWolfX;
    private float _renderedWolfDistance;
    private Bitmap[] _wolfFrames = [];
    private Bitmap? _wolfHitSprite;
    private double _wolfHitUntil;
    private int _shownWolfHits;
    private WolfRamPhase _shownRamPhase;
    private float _ramLaneX;
    private int _shownCountdown;
    private RaceSimulation? _offlineChase;
    private long _myUserId;
    private long _opponentId;
    private Phase _phase;
    private Track _offlineTrack;
    private bool _offlineSolo;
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
    private double _resultsShownAt;
    private bool _loopActive;
    private TimeSpan? _lastFrame;

    public GameView()
    {
        Focusable = true;
        _effects = new(() =>
        {
            var effects = new EffectsRenderer();
            effects.EventHappened += OnRaceEvent;
            return effects;
        });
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
    public bool IsWolfChase => _config?.Layout.HasWolfChase == true;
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
        if (IsWolfChase)
            SetupRemoteRacers([new(1, myName, false, 0, 0, 0, EquippedSkin), new(2, opponentName, false, 0, 0, 0)]);
        _countdownEnd = Now + seconds;
        _shownCountdown = 0;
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
        if (IsWolfChase)
            SetupRemoteRacers(started.Participants);
        _raceStart = Now;
        _phase = Phase.Racing;
        SoundSystem.Instance.Play(Sfx.Start);
        Begin();
    }

    /// <summary>Снапшот сервера: своя машина сверяется с предсказанием, соперник — подтягивается к присланному.</summary>
    public void ApplySnapshot(RaceSnapshotMessage snapshot)
    {
        if (_phase == Phase.Watching)
        {
            _tick = snapshot.Tick;
            _accumulator = 0;
            ApplyRemoteSnapshot(snapshot);
            return;
        }

        if (_phase != Phase.Racing || _me is null)
            return;

        // клиент должен идти чуть впереди сервера: отстал — догоняем
        if (_tick < snapshot.Tick)
            _tick = snapshot.Tick;
        if (IsWolfChase)
        {
            ApplyRemoteSnapshot(snapshot);
            if (_phase == Phase.Results)
                return;
        }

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
        _myUserId = 0;
        LoadTrack(TrackProfiles.Create(started.Track, started.Seed, started.TrackPieces));
        _me = null;
        _opponent = null;
        _offlineSecond = null;
        _chat.Clear();
        SetupRemoteRacers(started.Participants);
        _phase = Phase.Watching;
        Begin();
    }

    private void ApplyRemoteSnapshot(RaceSnapshotMessage snapshot)
    {
        _chaseState = snapshot.Chase;
        var caught = snapshot.Chase?.Caught == true;
        if (snapshot.Chase is { } wolf && (!_hasChaseSnapshot || caught))
        {
            _renderedWolfX = wolf.X;
            _renderedWolfDistance = wolf.Distance;
            _hasChaseSnapshot = true;
        }
        if (snapshot.Chase is not null && snapshot.Racers.Count < _observedRacers.Length)
            _observedRacers = _observedRacers.Where(entry => snapshot.Racers.Any(r => r.UserId == entry.Participant.UserId)).ToArray();
        foreach (var racer in snapshot.Racers)
            foreach (var (participant, view) in _observedRacers)
                if (participant.UserId == racer.UserId)
                    view.Apply(racer.State, snap: caught);
        if (caught)
            ShowResults([]);
    }

    private void SetupRemoteRacers(IReadOnlyList<RaceParticipantInfo> participants)
    {
        _observedRacers = participants.Select((participant, index) =>
        {
            _traffic!.PrepareSkin(participant.SkinNumber);
            float? startX = IsWolfChase ? _config!.Layout.Lanes[index].X : null;
            return (participant, new RemoteRacer(_world!, startX));
        }).ToArray();
    }

    public void SetOpponentLeft() => _opponentLeft = true;

    /// <summary>Итоги заезда поверх поля; Enter или Esc — закрыть.</summary>
    public void ShowResults(IReadOnlyList<string> lines)
    {
        SoundSystem.Instance.StopEngines();
        // погоня кончается разом для всех: звук один — пойман или волк остановлен (итоги сервера могут прийти вторыми)
        if (IsWolfChase && _phase != Phase.Results)
            SoundSystem.Instance.Play(_chaseState?.Caught == true ? Sfx.Lose : Sfx.Finish);
        _results = lines;
        _resultsShownAt = Now;
        _phase = Phase.Results;
        InvalidateVisual();
    }

    /// <summary>Локальный заезд для одного игрока или двоих (без сервера — физика та же, из Shared).</summary>
    public void StartOffline(Track track = Track.Suburbs, bool solo = false)
    {
        _offlineTrack = track;
        _offlineSolo = solo;
        // вдвоём за одной клавиатурой: левый игрок — WASD (левая сторона клавиатуры), правый — стрелки
        _myName = solo ? "Тренировка" : "Игрок 1 (WASD)";
        _opponentName = "Игрок 2 (стрелки)";
        _opponentLeft = false;
        NewRace(TrackProfiles.Create(track, Environment.TickCount));
        if (IsWolfChase)
        {
            _offlineChase = new RaceSimulation(_world!.Layout, _world.Seed);
            _offlineChase.AddPlayer(1, _myName, CarStats.Base);
            if (solo)
                _offlineChase.AddBot(2, "Бот", CarStats.Base);
            else
                _offlineChase.AddPlayer(2, _opponentName, CarStats.Base);
            _myUserId = 1;
            SetupRemoteRacers(_offlineChase.Participants
                .Select(p => new RaceParticipantInfo(p.Id, p.Login, p.IsBot, 0, 0, 0, p.Id == 1 ? EquippedSkin : CarSkins.Starter))
                .ToArray());
            _chaseState = _offlineChase.Chase;
        }
        else if (!solo)
            _offlineSecond = new PredictedRacer(_world!, CarStats.Base);
        _raceStart = Now;
        _phase = Phase.Offline;
        SoundSystem.Instance.Play(Sfx.Start);
        Begin();
    }

    public void Stop()
    {
        SoundSystem.Instance.StopEngines();
        SoundSystem.Instance.StopMusic();
        _phase = Phase.Idle;
        _results = [];
        _observedRacers = [];
        _offlineChase = null;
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
            _wolfFrames = [.. config.Appearance.WolfFrames.Select(file => LoadWolf(config, file))];
            _wolfHitSprite = config.Appearance.WolfHitTexture is { } hit ? LoadWolf(config, hit) : null;
        }
        else
        {
            _track!.Reset(config);
            _decor!.Reset(config);
        }

        _config = config;
        SoundSystem.Instance.PlayMusic(config.Theme); // у каждой локации своя мелодия; та же трасса — не перезапускаем
        _world = new RaceWorld(config.Layout, config.Seed);
        _chaseCourse = config.Layout.HasWolfChase ? new WolfChaseCourse(config.Layout, config.Seed) : null;
        _chaseState = _chaseCourse?.InitialState;
        _hasChaseSnapshot = false;
        _renderedWolfX = _chaseState?.X ?? 0;
        _renderedWolfDistance = _chaseState?.Distance ?? 0;
        _offlineChase = null;
        _shownWolfHits = 0;
        _wolfHitUntil = 0;
        _shownRamPhase = WolfRamPhase.None;
        _effects.Value.Reset();
        _observedRacers = [];
        _tick = 0;
        _lowGear = false;
        _secondLowGear = false;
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
            SoundSystem.Instance.StopEngines();
            if (!IsVisible)
                SoundSystem.Instance.StopMusic();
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
                if (_phase == Phase.Results)
                    break;
            }

            var alpha = (float)(_accumulator / RaceRules.TickSeconds);
            _me?.SetFrameAlpha(alpha);
            _offlineSecond?.SetFrameAlpha(alpha);
            _opponent?.Update((float)dt);
            foreach (var (_, view) in _observedRacers)
                view.Update((float)dt);
        }
        else if (_phase == Phase.Watching)
        {
            _accumulator = Math.Min(_accumulator + dt, RaceRules.TickSeconds);
            foreach (var (_, view) in _observedRacers)
                view.Update((float)dt);
        }

        if (_phase is Phase.Racing or Phase.Offline or Phase.Watching && _chaseState is { } wolf)
        {
            var alpha = 1 - MathF.Exp(-12 * (float)dt);
            _renderedWolfX += (wolf.X - _renderedWolfX) * alpha;
            _renderedWolfDistance += (wolf.Distance - _renderedWolfDistance) * alpha;
        }

        UpdateSound();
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
        else if (_offlineChase is { } chase)
        {
            var input = _offlineSolo ? ReadSoloInput() : ReadInput(_lowGear, Key.W, Key.S, Key.A, Key.D);
            chase.Participants[0].AddInputs(_tick + 1, [input.Pack()]);
            if (!_offlineSolo)
                chase.Participants[1].AddInputs(_tick + 1, [ReadInput(_secondLowGear, Key.Up, Key.Down, Key.Left, Key.Right).Pack()]);
            chase.Step();
            ApplyRemoteSnapshot(new RaceSnapshotMessage(0, chase.Tick, chase.Participants
                .Select(p => new RacerSnapshotEntry(p.Id, p.LastProcessedSeq, p.Racer.Capture())).ToArray(), chase.Chase));
            if (chase.IsOver)
                ShowResults([Tracks.FormatTime((int)Math.Round(chase.Time * 1000))]);
        }
        else
        {
            var input = _offlineSecond is null ? ReadSoloInput() : ReadInput(_lowGear, Key.W, Key.S, Key.A, Key.D);
            _me!.Step(input, time);
            _offlineSecond?.Step(ReadInput(_secondLowGear, Key.Up, Key.Down, Key.Left, Key.Right), time);
        }
        _tick++;
    }

    private RaceInput ReadSoloInput() => ReadInput(_lowGear, Key.Up, Key.Down, Key.Left, Key.Right, Key.W, Key.S, Key.A, Key.D);

    /// <summary>Двое за одной клавиатурой: левый — WASD, правый — стрелки, у каждого своя передача.</summary>
    private bool TwoLocalPlayers => _phase == Phase.Offline && (_offlineSecond is not null || _offlineChase is not null && !_offlineSolo);

    private RaceInput ReadInput(bool lowGear, params Key[] keys)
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
        return new RaceInput(up, down, (right ? 1 : 0) - (left ? 1 : 0), lowGear);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.R when _phase == Phase.Offline:
                StartOffline(_offlineTrack, solo: _offlineSolo);
                break;
            case Key.Enter when _phase == Phase.Results:
            case Key.Escape when _phase is Phase.Results or Phase.Offline or Phase.Watching:
                CloseRequested?.Invoke();
                break;
            // удержание клавиши шлёт повторные KeyDown — переключаем только по первому нажатию
            case Key.Space or Key.RightShift or Key.LeftShift when _phase is Phase.Countdown or Phase.Racing or Phase.Offline:
                if (_pressed.Add(e.Key))
                {
                    // вдвоём: правый Shift — у игрока на стрелках, левый Shift и Пробел — у игрока на WASD
                    if (e.Key == Key.RightShift && TwoLocalPlayers)
                        _secondLowGear = !_secondLowGear;
                    else
                        _lowGear = !_lowGear;
                    SoundSystem.Instance.Play(Sfx.Gear, volume: 0.5f);
                }
                break;
            case Key.M:
                SoundSystem.Instance.Muted = !SoundSystem.Instance.Muted;
                InvalidateVisual();
                break;
            case Key.N:
                SoundSystem.Instance.MusicEnabled = !SoundSystem.Instance.MusicEnabled;
                InvalidateVisual();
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
        if (IsWolfChase && _observedRacers.Length > 0)
        {
            DrawWolfChase(context);
            return;
        }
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
            DrawHalf(context, 0, _me, _myName, time, _myRaceSkin, _phase == Phase.Watching ? null : _lowGear);
            if (!solo)
            {
                DrawHalf(context, TrackConfig.HalfWidth, (IRacerView?)_offlineSecond ?? _opponent!, _opponentName, time, _opponentRaceSkin,
                    _offlineSecond is null ? null : _secondLowGear);
                context.FillRectangle(Brushes.Black, new Rect(TrackConfig.HalfWidth - 1, 0, 2, TrackConfig.ScreenHeight));
            }

            if (_opponentLeft && _phase != Phase.Results)
                DrawText(context, "Соперник вышел", TrackConfig.HalfWidth * 1.5, 150, 16, Brushes.White, centered: true);
            else if (_phase == Phase.Racing && _opponent is { } rival && _me is { } mine
                     && rival.Flags.HasFlag(RacerFlags.Finished) && !mine.Flags.HasFlag(RacerFlags.Finished))
                DrawText(context, $"{_opponentName} уже на финише — доезжайте", TrackConfig.HalfWidth / 2.0, 104, 11,
                    Brushes.Gold, centered: true);

            DrawBanner(context, screenWidth);
            DrawMutedBadge(context, screenWidth);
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
            DrawWatchingBadge(context, width, height);
        }
        DrawMutedBadge(context, width);
    }

    /// <summary>
    /// Фаза тарана волка. Расписание то же, что у сервера (<see cref="WolfChaseCourse.RamPhaseAt"/> по seed и времени),
    /// поэтому предупреждение не ждёт сети. Полоса тарана — у задней машины в начале прицеливания, как на сервере.
    /// </summary>
    private WolfRamPhase CurrentRamPhase()
    {
        var active = _chaseCourse is not null && _chaseState is { Caught: false } wolf
            && wolf.Hits < _config!.Layout.WolfHitsToFinish
            && _phase is Phase.Racing or Phase.Offline or Phase.Watching;
        var phase = active ? _chaseCourse!.RamPhaseAt(WorldTime) : WolfRamPhase.None;
        if (phase == WolfRamPhase.Aiming && _shownRamPhase != WolfRamPhase.Aiming && _observedRacers.Length > 0)
        {
            _ramLaneX = _observedRacers.MinBy(entry => entry.View.Distance).View.CarX;
            SoundSystem.Instance.Play(Sfx.RamWarning);
        }
        _shownRamPhase = phase;
        return phase;
    }

    /// <summary>Красная полоса перед волком: туда он рванёт. Пока целится — мигает, во время рывка — ярче.</summary>
    private void DrawRamLane(DrawingContext context, int roadX, float camera, WolfRamPhase phase, double now)
    {
        if (phase is not (WolfRamPhase.Aiming or WolfRamPhase.Charging))
            return;

        var alpha = phase == WolfRamPhase.Charging ? 110 : (byte)(40 + 50 * (0.5 + 0.5 * Math.Sin(now * 12)));
        var brush = new SolidColorBrush(Color.FromArgb((byte)alpha, 224, 58, 46));
        var wolfTop = TrackConfig.CarScreenY - Math.Round(_renderedWolfDistance - camera);
        const int width = 28, length = 150;
        context.FillRectangle(brush, new Rect(roadX + _ramLaneX - width / 2.0, wolfTop - length, width, length + WolfChaseCourse.WolfSize.Height));
    }

    private static Bitmap LoadWolf(TrackConfig config, string file) =>
        SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/cars/{file}", WolfChaseCourse.WolfSize);

    /// <summary>
    /// Волк: кадры езды по кругу (крутятся колёса), после каждого его столкновения — полсекунды кадр удара
    /// со звёздами и искры у капота.
    /// </summary>
    private void DrawWolf(DrawingContext context, int roadX, float camera, double now)
    {
        var hits = _chaseState?.Hits ?? 0;
        if (hits > _shownWolfHits)
        {
            _wolfHitUntil = now + 0.5;
            var front = _renderedWolfDistance + TrackConfig.ScreenHeight - TrackConfig.CarScreenY;
            _effects.Value.WolfHit(_renderedWolfX, front, now);
            SoundSystem.Instance.Play(Sfx.WolfHit);
        }
        _shownWolfHits = hits;

        var sprite = now < _wolfHitUntil && _wolfHitSprite is not null ? _wolfHitSprite
            : _wolfFrames.Length > 0 ? _wolfFrames[(int)(now * 12) % _wolfFrames.Length]
            : null;
        if (sprite is null)
            return;

        var wolfY = TrackConfig.CarScreenY - Math.Round(_renderedWolfDistance - camera);
        context.DrawImage(sprite, new Rect(roadX + _renderedWolfX - sprite.PixelSize.Width / 2.0, wolfY,
            sprite.PixelSize.Width, sprite.PixelSize.Height));
    }

    /// <summary>Общая камера и шкала волка для сельской погони.</summary>
    private void DrawWolfChase(DrawingContext context)
    {
        const int roadX = (TrackConfig.ScreenWidth - TrackConfig.PieceWidth) / 2;
        var scale = Math.Min(Bounds.Width / TrackConfig.ScreenWidth, Bounds.Height / TrackConfig.ScreenHeight);
        var x = (Bounds.Width - TrackConfig.ScreenWidth * scale) / 2;
        var y = (Bounds.Height - TrackConfig.ScreenHeight * scale) / 2;
        using var field = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
        using var screen = context.PushClip(new Rect(0, 0, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight));

        var rear = _observedRacers.Min(entry => entry.View.Distance);
        var camera = Math.Max(0, Math.Min(rear - 23, _renderedWolfDistance + 35));
        var ramPhase = CurrentRamPhase();
        context.FillRectangle(ChaseSidebarBrush, new Rect(0, 0, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight));
        using (context.PushClip(new Rect(roadX, 0, TrackConfig.PieceWidth, TrackConfig.ScreenHeight)))
        {
            _track!.Draw(context, roadX, camera);
            _decor!.Draw(context, roadX, camera, WorldTime);
            _obstacleRenderer!.DrawChase(context, roadX, camera, _chaseCourse!, _chaseState?.FrontDistance ?? 0);

            var now = Now;
            foreach (var (_, view) in _observedRacers)
            {
                _effects.Value.Update(view, now);
                _effects.Value.DrawUnder(context, roadX, camera, view, now);
            }

            DrawRamLane(context, roadX, camera, ramPhase, now);
            DrawWolf(context, roadX, camera, now);

            foreach (var (participant, view) in _observedRacers)
            {
                _traffic!.DrawPlayer(context, roadX, view.CarX, view.Flags, now, participant.SkinNumber, view.Distance - camera);
                _effects.Value.DrawOver(context, roadX, camera, view, now);
            }
            _effects.Value.DrawWorld(context, roadX, camera, now);
        }

        var layout = _config!.Layout;
        for (var index = 0; index < _observedRacers.Length; index++)
        {
            var (participant, view) = _observedRacers[index];
            using var row = context.PushTransform(Matrix.CreateTranslation(24, index * 75));
            bool? lowGear = _phase is Phase.Watching or Phase.Results ? null
                : _offlineChase is not null ? (index == 0 ? _lowGear : _offlineSolo ? null : _secondLowGear)
                : participant.Login == _myName ? _lowGear : null;
            DrawRaceHud(context, 0, view, participant.Login, layout, coinsTotal: 0, lowGear); // в погоне монет нет
        }

        var hits = _chaseState?.Hits ?? 0;
        var right = TrackConfig.ScreenWidth - roadX + 30;
        context.FillRectangle(ShadeBrush, new Rect(right, 6, 116, 72), 4);
        DrawText(context, "Волк", right + 8, 11, 14, Brushes.White);
        DrawText(context, $"Столкновения {hits}/{layout.WolfHitsToFinish}", right + 8, 35, 10, Brushes.White);
        DrawProgressBar(context, new Rect(right + 8, 58, 100, 5), (float)hits / layout.WolfHitsToFinish);
        if (ramPhase is WolfRamPhase.Aiming or WolfRamPhase.Charging)
        {
            // прицеливание мигает, рывок — сплошная плашка
            if (ramPhase == WolfRamPhase.Charging || (int)(Now * 6) % 2 == 0)
                context.FillRectangle(RamWarningBrush, new Rect(right, 84, 116, 44), 4);
            DrawText(context, "ТАРАН!", right + 8, 87, 15, Brushes.White);
            DrawText(context, "Уйди с красной полосы", right + 8, 110, 10, Brushes.White);
        }
        else if (_phase == Phase.Countdown || hits == 0)
        {
            var hint = Format("Сверни перед препятствием. Касание волка завершает погоню. Красная полоса — волк идёт на таран, уйди с неё.",
                10, Brushes.LightGray);
            hint.MaxTextWidth = 110;
            context.DrawText(hint, new Point(right + 4, 90));
        }

        DrawBanner(context);
        DrawMutedBadge(context, TrackConfig.ScreenWidth);
        if (_phase == Phase.Watching)
            DrawWatchingBadge(context, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight);
        else if (_opponentLeft && _phase != Phase.Results)
            DrawText(context, "Напарник вышел", 30, 85, 11, Brushes.White);
        DrawChat(context);
        if (_phase == Phase.Results)
            DrawResults(context, title: _chaseState?.Caught == true ? "Волк догнал машину" : "Волк остановлен",
                exitHint: _myUserId == 0 ? "Enter — к списку игр" : "Enter — в лобби");
    }

    /// <summary>Рисует дорогу, препятствия, машины и данные заезда.</summary>
    private void DrawHalf(DrawingContext context, int offsetX, IRacerView racer, string name, float time, byte skin,
        bool? lowGear = null)
    {
        using var _ = context.PushClip(new Rect(offsetX, 0, TrackConfig.HalfWidth, TrackConfig.ScreenHeight));
        _track!.Draw(context, offsetX, racer.Distance, racer.Speed);
        _traffic!.DrawMud(context, offsetX, racer.Distance, _world!);
        var now = Now;
        _effects.Value.Update(racer, now);
        _effects.Value.DrawUnder(context, offsetX, racer.Distance, racer, now);
        _decor!.Draw(context, offsetX, racer.Distance, time);
        _coinRenderer.Value.Draw(context, offsetX, racer.Distance, _world!.Coins, racer.CoinTaken);
        _obstacleRenderer!.Draw(context, offsetX, racer.Distance, _world!.Obstacles, racer.ObstacleX);
        _traffic.DrawTraffic(context, offsetX, racer.Distance, _world, time);
        _traffic.DrawBolide(context, offsetX, racer.Distance, racer, _world.BolideX);
        _traffic.DrawPlayer(context, offsetX, racer.CarX, racer.Flags, now, skin);
        _effects.Value.DrawOver(context, offsetX, racer.Distance, racer, now);

        DrawRaceHud(context, offsetX, racer, name, _world.Layout, _world.Coins.Count, lowGear);
    }

    private static void DrawRaceHud(DrawingContext context, int offsetX, IRacerView racer, string name, TrackLayout layout,
        int coinsTotal, bool? lowGear = null)
    {
        const int maxPanelWidth = 104, padding = 6, top = 6;
        var panelHeight = coinsTotal > 0 ? 86 : 72;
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
        if (lowGear is { } low) // передачу знаем только у своих машин: в снапшоте её нет
            DrawText(context, low ? "1" : "2", left + panelWidth - padding - 8, top + 23, 12, low ? Brushes.Orange : Brushes.LightGray);

        var finished = racer.Flags.HasFlag(RacerFlags.Finished);
        if (!layout.HasWolfChase)
        {
            var progress = finished ? 1f : Math.Clamp(
                (racer.Distance - RaceRules.StartDistance) / (layout.FinishDistance - RaceRules.StartDistance), 0f, 1f);
            DrawProgressBar(context, new Rect(x, top + 43, barWidth, 5), progress);
        }

        var time = Tracks.FormatTime((int)Math.Round(racer.RaceTime * 1000));
        DrawText(context, $"{(finished ? "Финиш" : "Время")} {time}", x, top + (layout.HasWolfChase ? 46 : 53), 11, Brushes.White);
        if (coinsTotal > 0)
            DrawText(context, $"Монеты {racer.CoinsCollected}/{coinsTotal}", x, top + 67, 11, Brushes.Gold);
    }

    private static void DrawProgressBar(DrawingContext context, Rect bar, float progress)
    {
        context.FillRectangle(ProgressTrackBrush, bar, 2);
        if (progress > 0)
            context.FillRectangle(Brushes.Gold, bar.WithWidth(bar.Width * progress), 2);
    }

    /// <summary>Отсчёт «3, 2, 1» до старта, «СТАРТ!» в первую секунду заезда и подсказка по управлению.</summary>
    private void DrawBanner(DrawingContext context, double width = TrackConfig.ScreenWidth)
    {
        string? text = null;
        double pop = 0, opacity = 1;
        if (_phase == Phase.Countdown)
        {
            var left = _countdownEnd - Now;
            text = Math.Max(1, (int)Math.Ceiling(left)).ToString(CultureInfo.InvariantCulture);
            pop = left - Math.Floor(left); // каждая цифра «выскакивает» крупной и за секунду садится на место
        }
        else if (_phase == Phase.Racing && Now - _raceStart < GoBannerSeconds)
        {
            text = "СТАРТ!";
            opacity = 1 - (Now - _raceStart) / GoBannerSeconds;
        }

        if (text is not null)
        {
            using var fade = context.PushOpacity(Math.Clamp(opacity, 0, 1));
            var size = 48 * (1 + 0.45 * pop * pop);
            DrawText(context, text, width / 2, 144 - size / 2, size, Brushes.Gold, centered: true);
        }
        DrawControlsHint(context, width);
    }

    /// <summary>
    /// Управление на отсчёте и первые секунды заезда (потом гаснет). Один игрок — WASD или стрелки по выбору;
    /// двое за одной клавиатурой — WASD над левой половиной, стрелки над правой.
    /// </summary>
    private void DrawControlsHint(DrawingContext context, double width)
    {
        var shown = _phase switch
        {
            Phase.Countdown => 0,
            Phase.Racing or Phase.Offline => Now - _raceStart,
            _ => double.MaxValue,
        };
        if (shown >= ControlsHintSeconds)
            return;

        using var fade = context.PushOpacity(Math.Clamp(ControlsHintSeconds - shown, 0, 1));
        using var smooth = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality });
        var (wasd, arrows) = _keyIcons.Value;
        const double top = 186, icon = 36;

        if (TwoLocalPlayers)
        {
            DrawKeysCard(context, wasd, width * 0.25, top, "Левый Shift — передача");
            DrawKeysCard(context, arrows, width * 0.75, top, "Правый Shift — передача");
            return;
        }

        var center = width / 2;
        context.FillRectangle(ShadeBrush, new Rect(center - 112, top, 224, 70), 6);
        context.DrawImage(wasd, new Rect(center - 22 - icon, top + 2, icon, icon));
        DrawText(context, "или", center, top + 13, 10, Brushes.White, centered: true);
        context.DrawImage(arrows, new Rect(center + 22, top + 2, icon, icon));
        DrawText(context, "Пробел — передача 1/2", center, top + 40, 10, Brushes.White, centered: true);
        DrawText(context, _phase == Phase.Offline ? "M — звук · N — музыка" : "Enter — чат · M — звук · N — музыка",
            center, top + 54, 9, Brushes.LightGray, centered: true);
    }

    private static void DrawKeysCard(DrawingContext context, Bitmap keys, double center, double top, string gear)
    {
        const double icon = 36;
        context.FillRectangle(ShadeBrush, new Rect(center - 70, top, 140, 70), 6);
        context.DrawImage(keys, new Rect(center - icon / 2, top + 2, icon, icon));
        DrawText(context, gear, center, top + 40, 9, Brushes.White, centered: true);
        DrawText(context, "M — звук · N — музыка", center, top + 54, 9, Brushes.LightGray, centered: true);
    }

    private static void DrawMutedBadge(DrawingContext context, double width)
    {
        var text = SoundSystem.Instance switch
        {
            { Available: false } => null,
            { Muted: true } => "Звук выключен (M)",
            { MusicEnabled: false } => "Музыка выключена (N)",
            _ => null,
        };
        if (text is not null)
            DrawText(context, text, width / 2, 4, 9, Brushes.LightGray, centered: true);
    }

    /// <summary>
    /// Чьи машины слышно: своя (в офлайне вдвоём — обе), у зрителя — первая из показанных.
    /// Соперника не слышно, иначе его удары путаются со своими.
    /// </summary>
    private (IRacerView? First, IRacerView? Second) AudibleRacers()
    {
        if (_observedRacers.Length == 0)
            return (_me, _offlineSecond);
        if (_phase == Phase.Watching)
            return (_observedRacers[0].View, null);

        IRacerView? mine = null, second = null;
        foreach (var (participant, view) in _observedRacers)
        {
            // на отсчёте погони участники ещё временные (id 1 и 2), поэтому сверяем и по логину
            if (participant.UserId == _myUserId || participant.Login == _myName)
                mine ??= view;
            else if (_offlineChase is not null && !_offlineSolo)
                second = view;
        }
        return (mine, second);
    }

    private void OnRaceEvent(IRacerView racer, EffectsRenderer.RaceEvent raceEvent)
    {
        var (first, second) = AudibleRacers();
        if (!ReferenceEquals(racer, first) && !ReferenceEquals(racer, second))
            return;
        // финиш погони озвучивает ShowResults: там ясно, пойман ли волк
        if (raceEvent == EffectsRenderer.RaceEvent.Finish && IsWolfChase)
            return;

        var sound = SoundSystem.Instance;
        switch (raceEvent)
        {
            case EffectsRenderer.RaceEvent.Crash: sound.Play(Sfx.Crash); break;
            case EffectsRenderer.RaceEvent.Bump: sound.Play(Sfx.Bump, volume: 0.8f); break;
            case EffectsRenderer.RaceEvent.Skid: sound.Play(Sfx.Skid, volume: 0.6f); break;
            // монеты в ряду идут подряд — чуть разная высота, чтобы не звенело одной нотой
            case EffectsRenderer.RaceEvent.Coin: sound.Play(Sfx.Coin, volume: 0.6f, pitch: 1f + racer.CoinsCollected % 3 * 0.06f); break;
            case EffectsRenderer.RaceEvent.Bolide: sound.Play(Sfx.Bolide); break;
            case EffectsRenderer.RaceEvent.Finish: sound.Play(Sfx.Finish); break;
        }
    }

    /// <summary>Каждый кадр: сигналы отсчёта и моторы (высота тона — от скорости машины).</summary>
    private void UpdateSound()
    {
        var sound = SoundSystem.Instance;
        if (!sound.Available)
            return;

        if (_phase == Phase.Countdown)
        {
            var number = Math.Max(1, (int)Math.Ceiling(_countdownEnd - Now));
            if (number != _shownCountdown)
            {
                _shownCountdown = number;
                sound.Play(Sfx.Countdown);
            }
        }

        if (_phase is Phase.Results or Phase.Idle)
        {
            sound.StopEngines();
            return;
        }

        var (first, second) = AudibleRacers();
        var volume = _phase == Phase.Watching ? 0.2f : 0.35f;
        sound.SetEngine(0, first is null ? null : first.Speed / CarStats.Base.MaxSpeed, volume);
        sound.SetEngine(1, second is null ? null : second.Speed / CarStats.Base.MaxSpeed, 0.25f);
    }

    private void DrawChat(DrawingContext context)
    {
        var now = Now;
        _chat.RemoveAll(line => now - line.Time > ChatLineSeconds);
        // снизу оставляем место под строку ввода чата (она поверх поля, в LobbyWindow)
        var y = TrackConfig.ScreenHeight - 22 - _chat.Count * 12;
        foreach (var (text, time) in _chat)
        {
            // последние полторы секунды строка плавно гаснет, а не пропадает рывком
            var left = ChatLineSeconds - (now - time);
            using var fade = context.PushOpacity(Math.Clamp(left / ChatFadeSeconds, 0, 1));
            var formatted = Format(text, 9, Brushes.White);
            context.FillRectangle(ChatBrush, new Rect(2, y - 1, formatted.Width + 8, 12), 3);
            context.DrawText(formatted, new Point(6, y));
            y += 12;
        }
    }

    /// <summary>Плашка режима зрителя: мигающая «запись» и подсказка, как выйти.</summary>
    private void DrawWatchingBadge(DrawingContext context, double width, double height)
    {
        var label = Format("НАБЛЮДЕНИЕ · Esc — выйти", 11, Brushes.White);
        var left = (width - label.Width) / 2 + 6;
        context.FillRectangle(ShadeBrush, new Rect(left - 19, height - 24, label.Width + 27, 20), 10);
        if ((int)(Now * 2) % 2 == 0)
            context.DrawEllipse(RamWarningBrush, null, new Point(left - 9, height - 14), 4, 4);
        context.DrawText(label, new Point(left, height - 21));
    }

    private void DrawResults(DrawingContext context, int screenWidth = TrackConfig.ScreenWidth,
        int screenHeight = TrackConfig.ScreenHeight, string exitHint = "Enter — в лобби", string title = "Итоги заезда")
    {
        const double width = 420, lineHeight = 20;
        var height = 62 + _results.Count * lineHeight;
        var left = (screenWidth - width) / 2;
        var top = (screenHeight - height) / 2;

        // окно итогов проявляется и чуть всплывает (за 0,3 с), поле под ним затемняется
        var appear = Math.Clamp((Now - _resultsShownAt) / ResultsAppearSeconds, 0, 1);
        var eased = 1 - Math.Pow(1 - appear, 3);
        using var fade = context.PushOpacity(eased);
        context.FillRectangle(ShadeBrush, new Rect(0, 0, screenWidth, screenHeight));
        using var slide = context.PushTransform(Matrix.CreateTranslation(0, (1 - eased) * 14));

        var panel = new Rect(left, top, width, height);
        context.DrawRectangle(ResultsPanelBrush, ResultsBorderPen, panel, 6, 6);
        DrawText(context, title, screenWidth / 2.0, top + 8, 17, Brushes.Gold, centered: true);
        for (var i = 0; i < _results.Count; i++)
        {
            var rowTop = top + 34 + i * lineHeight;
            if (i % 2 == 0)
                context.FillRectangle(ResultsStripeBrush, new Rect(left + 8, rowTop - 2, width - 16, lineHeight), 3);
            var mine = _myName.Length > 0 && _results[i].Contains(_myName, StringComparison.Ordinal);
            DrawText(context, _results[i], left + 16, rowTop, 12, mine ? MyResultBrush : Brushes.White);
        }

        var hint = Format(exitHint, 10, Brushes.White);
        var hintLeft = (screenWidth - hint.Width) / 2;
        context.FillRectangle(ResultsStripeBrush, new Rect(hintLeft - 10, top + height - 22, hint.Width + 20, 16), 8);
        context.DrawText(hint, new Point(hintLeft, top + height - 21));
    }

    private static void DrawText(DrawingContext context, string text, double x, double y, double size, IBrush brush, bool centered = false)
    {
        var formatted = Format(text, size, brush);
        context.DrawText(formatted, new Point(centered ? x - formatted.Width / 2 : x, y));
    }

    private static FormattedText Format(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
}

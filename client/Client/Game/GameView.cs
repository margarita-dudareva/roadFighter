using System.Diagnostics;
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
public sealed partial class GameView : Control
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

    /// <summary>Каким протоколом идут ввод и снапшоты («Сеть: TCP + UDP» и т. п.) — показывается в сетевом заезде.</summary>
    public Func<string>? NetworkStatus { get; set; }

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
}

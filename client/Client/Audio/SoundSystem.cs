using Avalonia.Platform;
using Silk.NET.OpenAL;

namespace RoadFighter.Client.Audio;

/// <summary>Короткие звуки игры (файлы assets/categories/sounds, их синтезирует tools/sound/make_sounds.py).
/// Музыка локаций — assets/categories/music/&lt;тема трассы&gt;.wav (tools/sound/make_music.py).</summary>
public enum Sfx { Countdown, Start, Crash, Bump, Skid, Coin, Bolide, Finish, Lose, RamWarning, WolfHit, Gear }

/// <summary>
/// Звук через OpenAL Soft (Silk.NET; библиотеки под Windows и macOS идут в пакете Silk.NET.OpenAL.Soft.Native).
/// OpenAL сам смешивает несколько звуков и меняет высоту — так мотор «разгоняется» вместе с машиной.
/// Если звук не запустился (нет устройства, не загрузилась библиотека) или задан RF_NOSOUND=1,
/// <see cref="Available"/> = false и все методы ничего не делают: игра идёт без звука, но не падает.
/// Вызывать только из UI-потока.
/// </summary>
public sealed unsafe class SoundSystem
{
    private const int OneShotSources = 12;
    private const float MasterVolume = 0.7f;
    private const float MusicVolume = 0.32f;

    private static readonly Dictionary<Sfx, string> Files = new()
    {
        [Sfx.Countdown] = "countdown", [Sfx.Start] = "start", [Sfx.Crash] = "crash", [Sfx.Bump] = "bump",
        [Sfx.Skid] = "skid", [Sfx.Coin] = "coin", [Sfx.Bolide] = "bolide", [Sfx.Finish] = "finish",
        [Sfx.Lose] = "lose", [Sfx.RamWarning] = "ram_warning", [Sfx.WolfHit] = "wolf_hit", [Sfx.Gear] = "gear",
    };

    private static SoundSystem? _instance;

    private readonly AL? _al;
    private readonly Dictionary<Sfx, uint> _buffers = [];
    private readonly uint[] _oneShots = new uint[OneShotSources];
    private readonly Dictionary<int, uint> _engines = [];
    private uint _engineBuffer;
    private int _nextOneShot;
    private bool _muted;
    // музыку грузим при первом заезде на трассе (≈1 МБ на локацию), а не все шесть сразу
    private readonly Dictionary<string, uint> _musicBuffers = [];
    private uint _musicSource;
    private string? _musicTheme;
    private bool _musicEnabled = true;

    /// <summary>Создаётся при первом обращении (первый звук в игре), а не при старте окна.</summary>
    public static SoundSystem Instance => _instance ??= new SoundSystem();

    public bool Available => _al is not null;

    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            _al?.SetListenerProperty(ListenerFloat.Gain, value ? 0f : MasterVolume);
        }
    }

    /// <summary>Музыка вкл/выкл отдельно от звуков (клавиша N). Выключили — тишина, включили — музыка трассы снова.</summary>
    public bool MusicEnabled
    {
        get => _musicEnabled;
        set
        {
            _musicEnabled = value;
            if (_al is { } al && _musicTheme is not null)
            {
                if (value)
                    al.SourcePlay(_musicSource);
                else
                    al.SourcePause(_musicSource);
            }
        }
    }

    private SoundSystem()
    {
        if (Environment.GetEnvironmentVariable("RF_NOSOUND") == "1")
            return;

        try
        {
            var alc = ALContext.GetApi(soft: true);
            var al = AL.GetApi(soft: true);
            var device = alc.OpenDevice("");
            if (device == null)
                throw new InvalidOperationException("нет устройства вывода звука");
            var context = alc.CreateContext(device, null);
            alc.MakeContextCurrent(context);

            foreach (var (sfx, file) in Files)
                _buffers[sfx] = LoadBuffer(al, file);
            _engineBuffer = LoadBuffer(al, "engine");
            for (var i = 0; i < _oneShots.Length; i++)
                _oneShots[i] = al.GenSource();
            _musicSource = al.GenSource();
            al.SetSourceProperty(_musicSource, SourceBoolean.Looping, true);
            al.SetSourceProperty(_musicSource, SourceFloat.Gain, MusicVolume);
            al.SetListenerProperty(ListenerFloat.Gain, MasterVolume);
            if (al.GetError() != AudioError.NoError)
                throw new InvalidOperationException("ошибка OpenAL при загрузке звуков");
            _al = al;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"[Sound] звук выключен: {e.Message}");
        }
    }

    /// <summary>Проиграть звук один раз. Если все каналы заняты — заменяет самый старый.</summary>
    public void Play(Sfx sfx, float volume = 1f, float pitch = 1f)
    {
        if (_al is not { } al)
            return;

        var source = _oneShots[_nextOneShot];
        _nextOneShot = (_nextOneShot + 1) % _oneShots.Length;
        al.SourceStop(source);
        al.SetSourceProperty(source, SourceInteger.Buffer, (int)_buffers[sfx]);
        al.SetSourceProperty(source, SourceFloat.Gain, volume);
        al.SetSourceProperty(source, SourceFloat.Pitch, pitch);
        al.SourcePlay(source);
    }

    /// <summary>
    /// Мотор машины <paramref name="slot"/> (0 — своя, 1 — второй игрок за той же клавиатурой). Высота и громкость
    /// растут со скоростью; <paramref name="speedFraction"/> = null — заглушить.
    /// </summary>
    public void SetEngine(int slot, float? speedFraction, float volume = 0.35f)
    {
        if (_al is not { } al)
            return;

        if (!_engines.TryGetValue(slot, out var source))
        {
            if (speedFraction is null)
                return;
            source = al.GenSource();
            al.SetSourceProperty(source, SourceInteger.Buffer, (int)_engineBuffer);
            al.SetSourceProperty(source, SourceBoolean.Looping, true);
            _engines[slot] = source;
        }

        if (speedFraction is not { } speed)
        {
            al.SourceStop(source);
            return;
        }

        speed = Math.Clamp(speed, 0, 1.3f);
        al.SetSourceProperty(source, SourceFloat.Pitch, 0.75f + 1.35f * speed);
        al.SetSourceProperty(source, SourceFloat.Gain, volume * (0.55f + 0.45f * speed));
        al.GetSourceProperty(source, GetSourceInteger.SourceState, out var state);
        if ((SourceState)state != SourceState.Playing)
            al.SourcePlay(source);
    }

    /// <summary>Заглушить моторы (выход из заезда, итоги).</summary>
    public void StopEngines()
    {
        if (_al is not { } al)
            return;
        foreach (var source in _engines.Values)
            al.SourceStop(source);
    }

    /// <summary>
    /// Музыка локации по кругу (<paramref name="theme"/> — папка трассы: suburbs, forest…). Та же уже играет —
    /// ничего не делает, поэтому отсчёт и старт заезда музыку не перезапускают. Нет файла — тишина.
    /// </summary>
    public void PlayMusic(string theme)
    {
        if (_al is not { } al || theme == _musicTheme)
            return;

        al.SourceStop(_musicSource);
        _musicTheme = null;
        if (!_musicBuffers.TryGetValue(theme, out var buffer))
        {
            try
            {
                buffer = LoadBuffer(al, $"avares://RoadFighter.Client/Assets/Music/{theme}.wav");
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"[Sound] нет музыки «{theme}»: {e.Message}");
                return;
            }
            _musicBuffers[theme] = buffer;
        }

        al.SetSourceProperty(_musicSource, SourceInteger.Buffer, (int)buffer);
        _musicTheme = theme;
        if (_musicEnabled)
            al.SourcePlay(_musicSource);
    }

    public void StopMusic()
    {
        if (_al is not { } al || _musicTheme is null)
            return;
        al.SourceStop(_musicSource);
        _musicTheme = null;
    }

    private static uint LoadBuffer(AL al, string name)
    {
        var uri = name.StartsWith("avares://", StringComparison.Ordinal) ? name : $"avares://RoadFighter.Client/Assets/Sounds/{name}.wav";
        using var stream = AssetLoader.Open(new Uri(uri));
        var (samples, rate) = ReadWav(stream);
        var buffer = al.GenBuffer();
        fixed (short* data = samples)
            al.BufferData(buffer, BufferFormat.Mono16, data, samples.Length * sizeof(short), rate);
        return buffer;
    }

    /// <summary>Минимальный разбор WAV: PCM, 16 бит, моно — в таком виде их пишет tools/sound/make_sounds.py.</summary>
    private static (short[] Samples, int Rate) ReadWav(Stream stream)
    {
        using var reader = new BinaryReader(stream);
        if (new string(reader.ReadChars(4)) != "RIFF")
            throw new InvalidDataException("не WAV");
        reader.ReadInt32();
        if (new string(reader.ReadChars(4)) != "WAVE")
            throw new InvalidDataException("не WAV");

        var rate = 0;
        while (true)
        {
            var id = new string(reader.ReadChars(4));
            var size = reader.ReadInt32();
            if (id == "fmt ")
            {
                var format = reader.ReadInt16();
                var channels = reader.ReadInt16();
                rate = reader.ReadInt32();
                reader.ReadBytes(6);
                var bits = reader.ReadInt16();
                if (format != 1 || channels != 1 || bits != 16)
                    throw new InvalidDataException("нужен WAV PCM 16 бит моно");
                reader.ReadBytes(size - 16);
            }
            else if (id == "data")
            {
                // WAV хранит отсчёты little-endian — как в памяти x64 и Apple Silicon, копируем разом
                var samples = new short[size / 2];
                Buffer.BlockCopy(reader.ReadBytes(samples.Length * 2), 0, samples, 0, samples.Length * 2);
                return (samples, rate);
            }
            else
            {
                reader.ReadBytes(size + (size & 1));
            }
        }
    }
}

namespace RoadFighter.Client.Game;

public readonly record struct TrafficTexture(string File, bool FacesUp, int Height = TrackConfig.TrafficHeight);

/// <summary>
/// Настройки трассы: размеры виртуального экрана, геометрия кусков и имена текстур.
/// Все числа здесь — в пикселях виртуального разрешения (640×360, у каждого игрока половина 320×360).
/// </summary>
public sealed class TrackConfig
{
    // Виртуальное разрешение
    public const int ScreenWidth = 640;
    public const int ScreenHeight = 360;
    public const int HalfWidth = ScreenWidth / 2;

    // Куски дороги: размер одного куска равен размеру половины экрана
    public const int PieceWidth = HalfWidth;
    public const int PieceHeight = ScreenHeight;

    // Геометрия дороги внутри куска
    public const int AsphaltLeft = 99;
    public const int AsphaltRight = 217;
    public const int OncomingLaneX = 121;
    public const int OncomingLaneDividerX = 144;
    public const int ForwardLaneLeftX = 161;
    public const int ForwardLaneDividerX = 177;
    public const int ForwardLaneRightX = 197;
    public const int LeftShoulderX = AsphaltLeft - 9;
    public const int RightShoulderX = AsphaltRight + 9;

    // Положение машины и старта
    public const int CarScreenY = 260;
    /// <summary>
    /// Начальный distance. 0 — стартовый кусок занимает весь экран, линия старта и надпись внизу.
    /// Отрицательное значение сдвигает кусок вверх, и под ним остаётся пустота.
    /// </summary>
    public const float StartDistance = 0f;

    /// <summary>Ширина и высота машины (пока рисуется прямоугольником).</summary>
    public const int CarWidth = 19;
    public const int CarHeight = 41;

    /// <summary>
    /// Нижний край шахматной полосы в куске finish, в пикселях от его верха (на экране 320×360)
    /// — уже после подгонки finish под дорогу start (см. ScrollingTrack.AlignFinish).
    /// </summary>
    public const int FinishLineY = 43;

    // Положение дороги (внешние белые линии) в исходных файлах, в их пикселях — замерено по картинкам.
    // finish.png нарисован с более узкой дорогой, поэтому при загрузке его масштабируют и сдвигают по этим числам.
    public const float StartRoadLeftSrc = 383f;
    public const float StartRoadRightSrc = 792f;
    public const float FinishRoadLeftSrc = 350f;
    public const float FinishRoadRightSrc = 725f;

    // Декор: зоны по X (в координатах половины экрана), по краям можно уходить за экран
    public const int DecorLeftMaxX = 95;      // правый край левого декора не дальше этого X
    public const int DecorRightMinX = 222;    // левый край правого декора не левее этого X
    public const int DecorMinPerPiece = 10;
    public const int DecorMaxPerPiece = 20;    // включительно
    public const int DecorPlacementAttempts = 15;

    // Высота спрайтов декора на экране, px (исходники сильно больше — масштабируются при загрузке)
    public const int HouseHeight = 100;
    public const int TreeHeight = 60;
    public const int BushHeight = 26;

    // Поток машин. Скорость полосы, px/с: встречные едут сверху вниз (отрицательная скорость),
    // попутные — снизу вверх, но медленнее игрока. В одной полосе все машины едут с одной скоростью,
    // поэтому никогда не наезжают друг на друга.
    public const float OncomingLaneSpeed = -150f;
    public const float SlowLaneSpeed = 120f;   // ForwardLaneLeftX
    public const float FastLaneSpeed = 170f;   // ForwardLaneRightX
    /// <summary>Высота машины потока на экране, px (ширина — по пропорциям картинки).</summary>
    public const int TrafficHeight = 40;
    /// <summary>Кусок делится на столько слотов по высоте; в каждом слоте полосы — не больше одной машины.</summary>
    public const int TrafficSlotsPerPiece = 2;
    /// <summary>Отступ машины от краёв слота: между машинами одной полосы всегда не меньше 2×отступ.</summary>
    public const int TrafficSlotMargin = 20;
    /// <summary>Вероятность машины в слоте: попутные полосы и встречная.</summary>
    public const double ForwardTrafficChance = 0.4;
    public const double OncomingTrafficChance = 0.35;
    /// <summary>Попутные машины появляются с этого куска, встречные — с этого (чтобы старт был свободен).</summary>
    public const int FirstForwardTrafficPiece = 1;
    public const int FirstOncomingTrafficPiece = 2;

    // Грязь (лужи) на асфальте
    public const int MudHeight = 26;
    public const double MudChance = 0.45;
    /// <summary>Первый кусок, где может быть грязь.</summary>
    public const int FirstMudPiece = 2;

    /// <summary>Хитбокс меньше картинки на столько пикселей с каждой стороны — касание краешком прощается.</summary>
    public const int HitboxInset = 2;

    public int RoadLeft { get; init; } = AsphaltLeft;
    public int RoadRight { get; init; } = AsphaltRight;
    public int PlayerStartX { get; init; } = ForwardLaneLeftX;
    public int LeftAccidentX { get; init; } = OncomingLaneDividerX;
    public int FinishStripeY { get; init; } = FinishLineY;
    public (float Left, float Right)? EndTileRoadEdges { get; init; }
    public IReadOnlyList<TrafficLane>? Lanes { get; init; }

    // Ресурсы: avares://RoadFighter.Client/Assets/Road/{Theme}/track/{name}
    public string Theme { get; init; } = "suburbs";
    public string StartTexture { get; init; } = "start.png";
    public string TrackTexture { get; init; } = "track.png";
    public string FinishTexture { get; init; } = "finish.png";

    /// <summary>Файлы декора в assets/.../{Theme}/objects, их тип и высота на экране.</summary>
    public (string File, DecorKind Kind, int Height)[] DecorTextures { get; init; } =
    [
        ("house1.png", DecorKind.House, HouseHeight), ("house2.png", DecorKind.House, HouseHeight),
        ("tree1.png", DecorKind.Tree, TreeHeight), ("tree2.png", DecorKind.Tree, TreeHeight),
        ("bush.png", DecorKind.Bush, BushHeight), ("bush2.png", DecorKind.Bush, BushHeight),
        ("bush4.png", DecorKind.Bush, BushHeight)
    ];

    /// <summary>
    /// Машины потока в assets/.../{Theme}/cars и куда они смотрят на картинке: true — носом вверх.
    /// Картинку, смотрящую не туда, куда едет машина, разворачиваем при загрузке.
    /// </summary>
    public TrafficTexture[] TrafficTextures { get; init; } =
        [new("lada.png", true), new("geely.png", true), new("reno.png", true), new("matiz.png", false)];

    /// <summary>Путь к спрайту лужи относительно папки objects выбранной темы.</summary>
    public string MudTexture { get; init; } = "obstacles/puddle_of_oil.png";
    public string? MudTheme { get; init; }

    /// <summary>Спрайт машины игрока (assets/categories/player/game) нарисован носом вниз — при загрузке разворачиваем.</summary>
    public bool PlayerSpriteFacesUp { get; init; } = false;

    /// <summary>Сколько кусков в трассе: 0 = start, 1..N-2 = track, N-1 = finish.</summary>
    public int TrackPieces { get; init; } = 30;

    public int AccidentCount { get; init; } = 2;
    public int PedestrianCount { get; init; } = 3;

    /// <summary>
    /// Seed заезда — приходит от сервера в RaceStarted, один на всех игроков комнаты. Из него детерминированно
    /// строятся декор, поток машин и грязь, поэтому у обоих игроков трасса одинаковая.
    /// </summary>
    public int Seed { get; init; } = 12345;

    /// <summary>distance, при котором машина целиком (задний край) проехала финишную линию в последнем куске.</summary>
    public float FinishDistance => TrackPieces * PieceHeight - FinishStripeY - ScreenHeight + CarScreenY + CarHeight;

    public string TextureFor(int piece)
    {
        if (piece == 0) return StartTexture;
        if (piece == TrackPieces - 1) return FinishTexture;
        return TrackTexture;
    }
}

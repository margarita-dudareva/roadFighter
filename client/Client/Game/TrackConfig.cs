using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>Картинка машины потока и куда она смотрит на картинке: true — носом вверх.</summary>
public readonly record struct TrafficTexture(string File, bool FacesUp);

/// <summary>
/// Как выглядит трасса: картинки кусков, декор, машины потока, грязь и препятствия. Логика трассы (геометрия,
/// полосы, размеры хитбоксов) — в <see cref="Layout"/> из Shared, её же использует сервер. Порядок
/// <see cref="TrafficTextures"/> и <see cref="ObstacleTextures"/> совпадает с порядком размеров в Layout.
/// Все числа — в пикселях виртуального разрешения (640×360, у каждого игрока половина 320×360).
/// </summary>
public sealed class TrackConfig
{
    // Размеры экрана, кусков и машины — общие с сервером
    public const int ScreenWidth = RaceRules.ScreenWidth;
    public const int ScreenHeight = RaceRules.ScreenHeight;
    public const int HalfWidth = RaceRules.HalfWidth;
    public const int PieceWidth = RaceRules.PieceWidth;
    public const int PieceHeight = RaceRules.PieceHeight;
    public const int CarScreenY = RaceRules.CarScreenY;
    public const int CarWidth = RaceRules.CarWidth;
    public const int CarHeight = RaceRules.CarHeight;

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

    /// <summary>Логика трассы — общая с сервером.</summary>
    public required TrackLayout Layout { get; init; }

    public int RoadLeft => Layout.RoadLeft;
    public int RoadRight => Layout.RoadRight;
    public int TrackPieces => Layout.TrackPieces;
    /// <summary>Края дороги в кусках start/finish леса (они нарисованы в другом масштабе, чем track).</summary>
    public (float Left, float Right)? EndTileRoadEdges { get; init; }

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

    /// <summary>Машины потока в assets/.../{Theme}/cars — в порядке <see cref="TrackLayout.TrafficSprites"/>.</summary>
    public TrafficTexture[] TrafficTextures { get; init; } =
        [new("lada.png", true), new("geely.png", true), new("reno.png", true), new("matiz.png", false)];

    /// <summary>Путь к спрайту лужи относительно папки objects темы <see cref="MudTheme"/> (или своей).</summary>
    public string MudTexture { get; init; } = "obstacles/puddle_of_oil.png";
    public string? MudTheme { get; init; }

    /// <summary>Картинки препятствий относительно Assets/Road — в порядке <see cref="TrackLayout.Obstacles"/>.</summary>
    public string[] ObstacleTextures { get; init; } =
        ["suburbs/objects/obstacles/accident.png", "suburbs/objects/obstacles/human.png"];

    /// <summary>Спрайт машины игрока (assets/categories/player/game) нарисован носом вниз — при загрузке разворачиваем.</summary>
    public bool PlayerSpriteFacesUp { get; init; } = false;

    /// <summary>Seed заезда — от сервера (RaceStarted). Из него строится и декор, поэтому у всех он одинаковый.</summary>
    public int Seed { get; init; } = 12345;

    public string TextureFor(int piece)
    {
        if (piece == 0) return StartTexture;
        if (piece == TrackPieces - 1) return FinishTexture;
        return TrackTexture;
    }
}

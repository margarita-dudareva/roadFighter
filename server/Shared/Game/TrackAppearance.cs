namespace RoadFighter.Shared.Game;

public enum DecorKind { House, Tree, Bush }

/// <summary>Спрайт машины потока и его направление на картинке.</summary>
public readonly record struct TrafficTexture(string File, bool FacesUp);

/// <summary>Фоновый спрайт из objects. Положительная скорость направлена вверх вдоль трассы.</summary>
public readonly record struct MovingBackgroundTexture(string File, int X, int Height, float Speed);

/// <summary>Фоновый спрайт из objects у начала движения препятствия. Смещения заданы от точки старта.</summary>
public readonly record struct ObstacleLauncherTexture(string File, int Height, int OffsetX = 0, int OffsetY = 0);

/// <summary>Знак у обочины перед местом, откуда вылетает препятствие (предупреждение об обвале).</summary>
public readonly record struct WarningSignTexture(string File, int X, int Height, int Ahead);

/// <summary>Края дороги в исходных пикселях стартовой и финишной картинок.</summary>
public readonly record struct FinishTileAlignment((float Left, float Right) Start, (float Left, float Right) Finish);

/// <summary>Имена ресурсов и параметры отрисовки трассы.</summary>
public sealed class TrackAppearance
{
    public required string Theme { get; init; }
    public string StartTexture { get; init; } = "start.png";
    public string TrackTexture { get; init; } = "track.png";
    public string FinishTexture { get; init; } = "finish.png";

    /// <summary>Общие края дороги на стартовой и финишной картинках для выравнивания по геометрии трассы.</summary>
    public (float Left, float Right)? EndTileRoadEdges { get; init; }
    public FinishTileAlignment? FinishAlignment { get; init; }

    public (string File, DecorKind Kind, int Height)[] DecorTextures { get; init; } = [];
    public int DecorLeftMaxX { get; init; } = 95;
    public int DecorRightMinX { get; init; } = 222;
    public int DecorMinPerPiece { get; init; } = 10;
    public int DecorMaxPerPiece { get; init; } = 20;
    public bool DecorRightOnly { get; init; }
    public MovingBackgroundTexture? MovingBackground { get; init; }

    /// <summary>Файлы из cars в порядке размеров <see cref="TrackLayout.TrafficSprites"/>.</summary>
    public TrafficTexture[] TrafficTextures { get; init; } = [];

    /// <summary>Файл из objects. При заданном MudTheme берётся из другой темы.</summary>
    public string MudTexture { get; init; } = "obstacles/puddle_of_oil.png";
    public string? MudTheme { get; init; }

    /// <summary>Пути относительно Assets/Road в порядке <see cref="TrackLayout.Obstacles"/>.</summary>
    public string[] ObstacleTextures { get; init; } = [];
    public ObstacleLauncherTexture? ObstacleLauncher { get; init; }
    public WarningSignTexture? LauncherWarning { get; init; }
    public bool CrossingSpriteFacesLeft { get; init; }
    public bool PlayerSpriteFacesUp { get; init; }
    /// <summary>Болид трассы (cars/bolide.png) нарисован носом вверх. Если нет — при загрузке разворачиваем.</summary>
    public bool BolideFacesUp { get; init; } = true;
    /// <summary>Кадры езды волка (cars/…), меняются по кругу; пусто — трасса без погони.</summary>
    public string[] WolfFrames { get; init; } = [];
    /// <summary>Кадр «волк врезался» — показывается после каждого столкновения волка.</summary>
    public string? WolfHitTexture { get; init; }
}

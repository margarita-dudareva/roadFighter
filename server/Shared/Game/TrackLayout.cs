using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>Размер спрайта на экране (после обрезки прозрачных полей и масштабирования) — он же размер хитбокса.</summary>
public readonly record struct SpriteSize(int Width, int Height);

/// <summary>Полоса потока: X центра машин, скорость (px/с; отрицательная — едут вниз, навстречу игроку),
/// вероятность машины в слоте и первый кусок, где машины появляются.</summary>
public readonly record struct TrafficLane(int X, float Speed, double Chance, int FirstPiece);

/// <summary>Где стоит препятствие: X центра и, если оно переходит дорогу, куда идёт.</summary>
public readonly record struct ObstaclePlacement(int StartX, int? EndX = null);

/// <summary>Вид препятствия на трассе: размер, сколько штук, возможные места, скорость перехода дороги.</summary>
public sealed record ObstacleDefinition(SpriteSize Size, int Count, IReadOnlyList<ObstaclePlacement> Placements, float CrossingSpeed = 0);

/// <summary>
/// Всё, что нужно логике заезда об одной трассе: геометрия дороги, полосы потока, размеры машин, грязи
/// и препятствий. Без картинок — по этим же числам клиент масштабирует спрайты, поэтому хитбоксы на сервере
/// и на экране совпадают. Порядок <see cref="TrafficSprites"/> и <see cref="Obstacles"/> совпадает с порядком
/// картинок у клиента.
/// </summary>
public sealed class TrackLayout
{
    private static readonly TrafficLane[] DefaultLanes =
    [
        new(RaceRules.OncomingLaneX, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
        new(RaceRules.ForwardLaneLeftX, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
        new(RaceRules.ForwardLaneRightX, RaceRules.FastLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
    ];

    // Размеры замерены по картинкам assets/categories/road (обрезка по альфе ≥ 24, масштаб к высоте на экране)
    private static readonly SpriteSize Mud = new(32, RaceRules.MudHeight);

    public Track Track { get; init; } = Track.Suburbs;
    public int RoadLeft { get; init; } = RaceRules.AsphaltLeft;
    public int RoadRight { get; init; } = RaceRules.AsphaltRight;
    public int PlayerStartX { get; init; } = RaceRules.ForwardLaneLeftX;
    public int FinishStripeY { get; init; } = RaceRules.FinishLineY;
    /// <summary>Сколько кусков в трассе: 0 = start, 1..N-2 = track, N-1 = finish.</summary>
    public int TrackPieces { get; init; } = RaceRules.DefaultTrackPieces;
    public IReadOnlyList<TrafficLane> Lanes { get; init; } = DefaultLanes;
    public IReadOnlyList<SpriteSize> TrafficSprites { get; init; } = [];
    public SpriteSize MudSprite { get; init; } = Mud;
    public IReadOnlyList<ObstacleDefinition> Obstacles { get; init; } = [];

    /// <summary>distance, при котором машина целиком (задний край) проехала финишную линию в последнем куске.</summary>
    public float FinishDistance =>
        TrackPieces * RaceRules.PieceHeight - FinishStripeY - RaceRules.ScreenHeight + RaceRules.CarScreenY + RaceRules.CarHeight;

    /// <summary>Трассы, для которых есть графика. Остальные пока едут по геометрии «Пригорода».</summary>
    public static bool IsAvailable(Track track) => track is Track.Suburbs or Track.Forest;

    /// <param name="trackPieces">Длина трассы в кусках (по умолчанию 30). Короткие трассы нужны тестам.</param>
    public static TrackLayout For(Track track, int? trackPieces = null)
    {
        var pieces = trackPieces ?? RaceRules.DefaultTrackPieces;
        return track switch
        {
            Track.Forest => Forest(pieces),
            _ => Suburbs(track, pieces),
        };
    }

    private static TrackLayout Suburbs(Track track, int pieces)
    {
        const int roadLeft = RaceRules.AsphaltLeft, roadRight = RaceRules.AsphaltRight;
        return new TrackLayout
        {
            Track = track,
            TrackPieces = pieces,
            // lada, geely, reno, matiz
            TrafficSprites = [new(19, 40), new(22, 40), new(22, 40), new(22, 40)],
            Obstacles =
            [
                // авария: стоит у разделительной полосы или у правого края
                new(new SpriteSize(57, 62), 2, [new(RaceRules.OncomingLaneDividerX), new(roadRight)]),
                // пешеход переходит дорогу с обочины на обочину, когда машина подъезжает
                new(new SpriteSize(17, 18), 3, [new(roadLeft - 9, roadRight + 9), new(roadRight + 9, roadLeft - 9)], CrossingSpeed: 77f),
            ],
        };
    }

    private static TrackLayout Forest(int pieces)
    {
        const int roadRight = 194;
        return new TrackLayout
        {
            Track = Track.Forest,
            TrackPieces = pieces,
            RoadLeft = 126,
            RoadRight = roadRight,
            PlayerStartX = 177,
            FinishStripeY = 18,
            Lanes =
            [
                new(143, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
                new(177, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
            ],
            // bolide, mersedes, quadbike
            TrafficSprites = [new(18, 40), new(21, 40), new(19, 27)],
            // лесовоз занимает половину правой полосы, часть спрайта — на обочине
            Obstacles = [new(new SpriteSize(22, 94), 5, [new(roadRight - 6)])],
        };
    }
}

using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>Размер спрайта на экране (после обрезки прозрачных полей и масштабирования) — он же размер хитбокса.</summary>
public readonly record struct SpriteSize(int Width, int Height);

/// <summary>Полоса потока: X центра машин, скорость (px/с; отрицательная — едут вниз, навстречу игроку),
/// вероятность машины в слоте и первый кусок, где машины появляются.</summary>
public readonly record struct TrafficLane(int X, float Speed, double Chance, int FirstPiece);

public enum ObstacleMotion { Crossing, Thrown, Rolling }

/// <summary>Начальная и конечная позиции препятствия. Брошенное препятствие остаётся на дороге в конечной точке.</summary>
public readonly record struct ObstaclePlacement(int StartX, int? EndX = null, ObstacleMotion Motion = ObstacleMotion.Crossing);

/// <summary>Вид препятствия: размер, количество, расположение и реакция на столкновение.</summary>
/// <param name="Count">Среднее количество за заезд. Дробные значения округляются по seed заезда.</param>
/// <param name="ScorePenalty">Сколько очков снимается за столкновение с одним таким препятствием.</param>
/// <param name="CoinPenalty">Сколько подобранных монет теряется при столкновении («штраф монет»).</param>
public sealed record ObstacleDefinition(
    SpriteSize Size, double Count, IReadOnlyList<ObstaclePlacement> Placements,
    float CrossingSpeed = 0, bool SpinsCar = false, bool IsSlippery = false, int ScorePenalty = 0, int CoinPenalty = 0);

/// <summary>
/// Всё, что нужно логике заезда об одной трассе: геометрия дороги, полосы потока, размеры машин, грязи
/// и препятствий. Без картинок — по этим же числам клиент масштабирует спрайты, поэтому хитбоксы на сервере
/// и на экране совпадают. Порядок <see cref="TrafficSprites"/> и <see cref="Obstacles"/> совпадает с порядком
/// картинок у клиента.
/// </summary>
public sealed class TrackLayout
{
    // Размеры замерены по картинкам assets/categories/road (обрезка по альфе ≥ 24, масштаб к высоте на экране)
    private static readonly SpriteSize Mud = new(32, RaceRules.MudHeight);

    public required Track Track { get; init; }
    public required int RoadLeft { get; init; }
    public required int RoadRight { get; init; }
    public required int PlayerStartX { get; init; }
    /// <summary>Нижний край финишной полосы, в пикселях от верха последнего куска.</summary>
    public required int FinishStripeY { get; init; }
    /// <summary>Сколько кусков в трассе: 0 = start, 1..N-2 = track, N-1 = finish.</summary>
    public int TrackPieces { get; init; } = RaceRules.DefaultTrackPieces;
    public IReadOnlyList<TrafficLane> Lanes { get; init; } = [];
    public IReadOnlyList<SpriteSize> TrafficSprites { get; init; } = [];
    /// <summary>Размер лужи для трасс, на которых она появляется.</summary>
    public SpriteSize? MudSprite { get; init; } = Mud;
    public IReadOnlyList<ObstacleDefinition> Obstacles { get; init; } = [];
    public int WolfHitsToFinish { get; init; }
    public bool HasWolfChase => WolfHitsToFinish > 0;

    /// <summary>distance, при котором машина целиком (задний край) проехала финишную линию в последнем куске.</summary>
    public float FinishDistance =>
        TrackPieces * RaceRules.PieceHeight - FinishStripeY - RaceRules.ScreenHeight + RaceRules.CarScreenY + RaceRules.CarHeight;

    /// <summary>Трасса доступна в игровом меню.</summary>
    public static bool IsAvailable(Track track) => TrackProfile.IsTrackAvailable(track);

    /// <param name="trackPieces">Длина трассы в кусках (по умолчанию 30). Короткие трассы нужны тестам.</param>
    public static TrackLayout For(Track track, int? trackPieces = null) =>
        TrackProfile.ForRace(track).CreateLayout(track, trackPieces ?? RaceRules.DefaultTrackPieces);
}

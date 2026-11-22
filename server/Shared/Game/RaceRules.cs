namespace RoadFighter.Shared.Game;

/// <summary>
/// Общие правила и размеры игры. Всё в пикселях виртуального экрана 640×360 (у каждого игрока половина 320×360)
/// и в секундах. Одни и те же числа использует сервер (симуляция заезда) и клиент (предсказание и отрисовка).
/// </summary>
public static class RaceRules
{
    // Виртуальный экран и куски дороги (кусок = половина экрана)
    public const int ScreenWidth = 640;
    public const int ScreenHeight = 360;
    public const int HalfWidth = ScreenWidth / 2;
    public const int PieceWidth = HalfWidth;
    public const int PieceHeight = ScreenHeight;

    // Дорога «Пригорода» (у других трасс свои числа — в TrackLayout)
    public const int AsphaltLeft = 99;
    public const int AsphaltRight = 217;
    public const int OncomingLaneX = 121;
    public const int OncomingLaneDividerX = 144;
    public const int ForwardLaneLeftX = 161;
    public const int ForwardLaneDividerX = 177;
    public const int ForwardLaneRightX = 197;
    /// <summary>Нижний край финишной полосы в последнем куске, px от его верха.</summary>
    public const int FinishLineY = 43;
    public const int DefaultTrackPieces = 30;

    // Машина игрока: где она на экране и её хитбокс
    public const int CarScreenY = 260;
    public const int CarWidth = 19;
    public const int CarHeight = 41;
    /// <summary>Начальный distance: стартовый кусок занимает весь экран.</summary>
    public const float StartDistance = 0f;
    /// <summary>Хитбокс меньше картинки на столько пикселей с каждой стороны — касание краешком прощается.</summary>
    public const int HitboxInset = 2;

    // Симуляция: сервер и клиент шагают одним и тем же фиксированным шагом
    public const int TickRate = 30;
    public const float TickSeconds = 1f / TickRate;

    // Поток машин. В одной полосе все машины едут с одной скоростью, поэтому не наезжают друг на друга.
    public const float OncomingLaneSpeed = -150f;
    public const float SlowLaneSpeed = 120f;
    public const float FastLaneSpeed = 170f;
    public const int TrafficHeight = 40;
    /// <summary>Кусок делится на столько слотов по высоте; в каждом слоте полосы — не больше одной машины.</summary>
    public const int TrafficSlotsPerPiece = 2;
    /// <summary>Отступ машины от краёв слота: между машинами одной полосы всегда не меньше 2×отступ.</summary>
    public const int TrafficSlotMargin = 20;
    public const double ForwardTrafficChance = 0.4;
    public const double OncomingTrafficChance = 0.35;
    /// <summary>Попутные машины появляются с этого куска, встречные — с этого (чтобы старт был свободен).</summary>
    public const int FirstForwardTrafficPiece = 1;
    public const int FirstOncomingTrafficPiece = 2;

    // Грязь
    public const int MudHeight = 26;
    public const double MudChance = 0.45;
    public const int FirstMudPiece = 2;

    // Очки за заезд: места расставляются по очкам, поэтому они тем больше, чем быстрее заезд
    public const int MaxRaceScore = 3000;
    public const int ScorePerSecond = 10;
    public const int MinRaceScore = 10;

    public static int ScoreFor(float raceSeconds) =>
        Math.Max(MinRaceScore, MaxRaceScore - (int)(raceSeconds * ScorePerSecond));

    /// <summary>Мировая Y нижнего края машины: низ экрана — это distance, машина нарисована на CarScreenY.</summary>
    public static float CarBottom(float distance) => distance + ScreenHeight - CarScreenY - CarHeight;
}

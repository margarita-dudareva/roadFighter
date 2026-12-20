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
    /// <summary>Кусок делится на столько слотов по высоте; в каждом слоте полосы — не больше одной машины.</summary>
    public const int TrafficSlotsPerPiece = 2;
    /// <summary>Отступ машины от краёв слота: между машинами одной полосы всегда не меньше 2×отступ.</summary>
    public const int TrafficSlotMargin = 20;
    public const double ForwardTrafficChance = 0.4;
    /// <summary>Доля машин медленной попутной полосы, которые перестраиваются в соседнюю быструю (если там свободно).</summary>
    public const double LaneChangeChance = 0.35;
    /// <summary>Сколько секунд длится перестроение (сдвиг вбок и разгон до скорости новой полосы).</summary>
    public const float LaneChangeDuration = 1.2f;
    public const double OncomingTrafficChance = 0.35;
    /// <summary>Попутные машины появляются с этого куска, встречные — с этого (чтобы старт был свободен).</summary>
    public const int FirstForwardTrafficPiece = 1;
    public const int FirstOncomingTrafficPiece = 2;

    // Грязь
    public const int MudHeight = 26;
    public const double MudChance = 0.45;
    public const int FirstMudPiece = 2;

    // Монеты на трассе: цепочки по 3–5 монет вдоль полосы, примерно в каждом втором куске
    public const int CoinSize = 12;
    public const int CoinSpacing = 26;
    public const int CoinRowMin = 3;
    public const int CoinRowMax = 5;
    public const double CoinRowChance = 0.55;
    public const int FirstCoinPiece = 2;
    /// <summary>Сколько монет на счёт в профиле даёт одна подобранная монета.</summary>
    public const int CoinValue = 5;
    /// <summary>Сколько подобранных монет теряется при ударе о пешехода, козу или доску серфера («штраф монет»).</summary>
    public const int CoinPenalty = 2;

    // Болид: один раз за заезд выезжает снизу и обгоняет машину; касание — приз и болид трассы в коллекцию
    public const int BolideWidth = 21;
    public const int BolideHeight = 40;
    public const float BolideSpeed = 470f;
    /// <summary>
    /// Насколько ниже нижнего края экрана выезжает болид. Он быстрее любой машины (даже прокачанной), поэтому
    /// догоняет за 0,3–2 с; пока он под экраном, клиент мигает стрелкой в его полосе — успеваешь заметить и
    /// перестроиться к нему (или от него).
    /// </summary>
    public const float BolideSpawnBehind = 120f;
    public const float BolideSpawnMinSeconds = 8f;
    public const float BolideSpawnMaxSeconds = 20f;
    /// <summary>Монет на счёт за пойманный болид.</summary>
    public const int BolidePrizeCoins = 200;

    // Базовые очки за время заезда. Штрафы за препятствия учитываются в Racer.Score.
    public const int MaxRaceScore = 3000;
    public const int ScorePerSecond = 10;
    public const int MinRaceScore = 10;

    public static int ScoreFor(float raceSeconds) =>
        Math.Max(MinRaceScore, MaxRaceScore - (int)(raceSeconds * ScorePerSecond));

    /// <summary>Мировая Y нижнего края машины: низ экрана — это distance, машина нарисована на CarScreenY.</summary>
    public static float CarBottom(float distance) => distance + ScreenHeight - CarScreenY - CarHeight;
}

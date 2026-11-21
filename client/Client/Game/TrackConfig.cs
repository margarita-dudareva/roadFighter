namespace RoadFighter.Client.Game;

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

    // Ресурсы: avares://RoadFighter.Client/Assets/Road/{Theme}/track/{name}
    public string Theme { get; init; } = "suburbs";
    public string StartTexture { get; init; } = "start.png";
    public string TrackTexture { get; init; } = "track.png";
    public string FinishTexture { get; init; } = "finish.png";

    /// <summary>Файлы декора в assets/.../{Theme}/objects. Тип определяется по началу имени: house / tree / bush.</summary>
    public string[] DecorTextures { get; init; } =
        { "house1.png", "house2.png", "tree1.png", "tree2.png", "bush.png", "bush2.png", "bush4.png" };

    /// <summary>Сколько кусков в трассе: 0 = start, 1..N-2 = track, N-1 = finish.</summary>
    public int TrackPieces { get; init; } = 30;

    public int OilPuddleCount { get; init; } = 5;
    public int AccidentCount { get; init; } = 2;
    public int PedestrianCount { get; init; } = 3;

    /// <summary>Seed трассы (для детерминированной расстановки декора).</summary>
    public int Seed { get; init; } = 12345;

    /// <summary>distance, при котором машина целиком (задний край) проехала финишную линию в последнем куске.</summary>
    public float FinishDistance => TrackPieces * PieceHeight - FinishLineY - ScreenHeight + CarScreenY + CarHeight;

    public string TextureFor(int piece)
    {
        if (piece == 0) return StartTexture;
        if (piece == TrackPieces - 1) return FinishTexture;
        return TrackTexture;
    }
}

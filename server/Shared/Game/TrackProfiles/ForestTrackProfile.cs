using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>
/// Трасса 2 «Лес»: узкая дорога на две полосы, лесовоз, багги и «кубик» в потоке, перебегающие
/// сайгаки (замедление и штраф), лужи грязи (занос), лужи мёда и брёвна (закручивают машину).
/// Все X — в пикселях половины экрана (320 px): центры полос и края дороги сняты с картинки трассы.
/// <see cref="TrackProfile.Appearance"/> — картинки (нужны только клиенту), <c>CreateLayout</c> — геометрия,
/// поток и препятствия, по которым и сервер, и клиент строят один и тот же заезд из seed.
/// </summary>
internal sealed class ForestTrackProfile : TrackProfile
{
    private const int RoadLeft = 126;
    private const int RoadRight = 194;
    private const int PlayerStartX = 177;
    private const int OncomingX = 143;
    private const int TreeHeight = 48;
    private const int BushHeight = 26;

    public override Track Id => Track.Forest;
    public override bool IsAvailable => true;

    public override TrackAppearance Appearance => new()
    {
        Theme = "forest",
        BolideFacesUp = false, // этот же спрайт в потоке машин стоит с FacesUp = false
        EndTileRoadEdges = (269f, 384f),
        DecorTextures =
        [
            ("hut.png", DecorKind.House, 80),
            ("tree.png", DecorKind.Tree, TreeHeight),
            ("tree2.png", DecorKind.Tree, TreeHeight),
            ("bush2.png", DecorKind.Tree, TreeHeight / 2),
            ("bush.png", DecorKind.Tree, TreeHeight),
            ("tree3.png", DecorKind.Tree, TreeHeight),
            ("bush3.png", DecorKind.Bush, BushHeight),
            ("bush4.png", DecorKind.Bush, BushHeight),
            ("beam.png", DecorKind.Bush, 21),
        ],
        TrafficTextures = [new("mersedes.png", true), new("quadbike.png", true), new("buggy.png", true), new("cube.png", true)],
        MudTexture = "obstacles/honey_puddle_01.png", // в лесу вместо масла — разлитый мёд, тоже заносит
        ObstacleTextures =
        [
            "forest/cars/loggingtruck.png",
            "forest/objects/beam.png",
            "forest/objects/obstacles/saiga_run_01.png",
        ],
    };

    internal override TrackLayout CreateLayout(Track track, int trackPieces) => new()
    {
        Track = track,
        TrackPieces = trackPieces,
        RoadLeft = RoadLeft,
        RoadRight = RoadRight,
        PlayerStartX = PlayerStartX,
        FinishStripeY = 18,
        Lanes =
        [
            new(OncomingX, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
            new(PlayerStartX, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
        ],
        TrafficSprites = [new(21, 40), new(19, 27), new(19, 28), new(18, 21)],
        MudSprite = new SpriteSize(32, 24),
        // Лесовоз занимает половину правой полосы, часть спрайта на обочине. Упавшее бревно перекрывает
        // одну полосу — их объезжают, удар закручивает машину. Сайгаки перебегают дорогу (как козлы
        // в горах): наезд — замедление, штраф очков и монет.
        Obstacles =
        [
            new(new SpriteSize(22, 94), 5, [new(RoadRight - 6)], SpinsCar: true),
            new(new SpriteSize(32, 16), 3, [new(OncomingX), new(PlayerStartX)], SpinsCar: true),
            new(new SpriteSize(28, 21), 3, [new(RoadLeft - 18, RoadRight + 18), new(RoadRight + 18, RoadLeft - 18)],
                CrossingSpeed: 110f, ScorePenalty: 100, CoinPenalty: RaceRules.CoinPenalty),
        ],
    };
}

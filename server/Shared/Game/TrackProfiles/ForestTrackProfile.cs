using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

internal sealed class ForestTrackProfile : TrackProfile
{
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
        TrafficTextures = [new("mersedes.png", true), new("quadbike.png", true)],
        MudTheme = "suburbs",
        ObstacleTextures = ["forest/cars/loggingtruck.png", "forest/objects/beam.png"],
    };

    internal override TrackLayout CreateLayout(Track track, int trackPieces) => new()
    {
        Track = track,
        TrackPieces = trackPieces,
        RoadLeft = 126,
        RoadRight = RoadRight,
        PlayerStartX = PlayerStartX,
        FinishStripeY = 18,
        Lanes =
        [
            new(OncomingX, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
            new(PlayerStartX, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
        ],
        TrafficSprites = [new(21, 40), new(19, 27)],
        // Лесовоз занимает половину правой полосы, часть спрайта на обочине. Упавшее бревно перекрывает
        // одну полосу — их объезжают, удар закручивает машину.
        Obstacles =
        [
            new(new SpriteSize(22, 94), 5, [new(RoadRight - 6)], SpinsCar: true),
            new(new SpriteSize(32, 16), 3, [new(OncomingX), new(PlayerStartX)], SpinsCar: true),
        ],
    };
}

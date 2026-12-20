using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>
/// Трасса 1 «Пригород»: широкая дорога, попутный и встречный поток, лужи масла (занос),
/// пешеходы на переходе (замедление и штраф) и авария с грузовиком, которую надо объехать.
/// Все X — в пикселях половины экрана (320 px): центры полос и края дороги сняты с картинки трассы.
/// <see cref="TrackProfile.Appearance"/> — картинки (нужны только клиенту), <c>CreateLayout</c> — геометрия,
/// поток и препятствия, по которым и сервер, и клиент строят один и тот же заезд из seed.
/// </summary>
internal sealed class SuburbsTrackProfile : TrackProfile
{
    private const int RoadLeft = 99;
    private const int RoadRight = 217;
    private const int PlayerStartX = 161;
    private const int HouseHeight = 100;
    private const int TreeHeight = 60;
    private const int BushHeight = 26;

    public override Track Id => Track.Suburbs;
    public override bool IsAvailable => true;

    public override TrackAppearance Appearance => new()
    {
        Theme = "suburbs",
        FinishAlignment = new((383f, 792f), (350f, 725f)),
        DecorTextures =
        [
            ("house1.png", DecorKind.House, HouseHeight),
            ("house2.png", DecorKind.House, HouseHeight),
            ("tree1.png", DecorKind.Tree, TreeHeight),
            ("tree2.png", DecorKind.Tree, TreeHeight),
            ("bush.png", DecorKind.Bush, BushHeight),
            ("bush2.png", DecorKind.Bush, BushHeight),
            ("bush4.png", DecorKind.Bush, BushHeight),
        ],
        TrafficTextures = [new("lada.png", true), new("geely.png", true), new("reno.png", true), new("matiz.png", false)],
        ObstacleTextures = ["suburbs/objects/obstacles/accident.png", "suburbs/objects/obstacles/human.png"],
    };

    internal override TrackLayout CreateLayout(Track track, int trackPieces) => new()
    {
        Track = track,
        TrackPieces = trackPieces,
        RoadLeft = RoadLeft,
        RoadRight = RoadRight,
        PlayerStartX = PlayerStartX,
        FinishStripeY = 43,
        Lanes =
        [
            new(121, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
            new(PlayerStartX, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
            new(197, RaceRules.FastLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
        ],
        TrafficSprites = [new(19, 40), new(22, 40), new(22, 40), new(22, 40)],
        Obstacles =
        [
            // Авария у разделительной полосы или у правого края.
            new(new SpriteSize(57, 62), 2, [new(144), new(RoadRight)]),
            // Пешеход переходит с обочины на обочину при приближении машины.
            new(new SpriteSize(17, 18), 3, [new(RoadLeft - 9, RoadRight + 9), new(RoadRight + 9, RoadLeft - 9)],
                CrossingSpeed: 77f, ScorePenalty: 100, CoinPenalty: RaceRules.CoinPenalty),
        ],
    };
}

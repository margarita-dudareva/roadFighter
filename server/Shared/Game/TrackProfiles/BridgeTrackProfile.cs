using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>
/// Трасса 3 «Мост»: четыре полосы и «пробка» — машин в потоке больше, чем на других трассах;
/// выпавшие с грузовиков коробки и палеты (замедление) и ямы (занос).
/// Все X — в пикселях половины экрана (320 px): центры полос и края дороги сняты с картинки трассы.
/// <see cref="TrackProfile.Appearance"/> — картинки (нужны только клиенту), <c>CreateLayout</c> — геометрия,
/// поток и препятствия, по которым и сервер, и клиент строят один и тот же заезд из seed.
/// </summary>
internal sealed class BridgeTrackProfile : TrackProfile
{
    private const int OuterOncomingX = 112;
    private const int InnerOncomingX = 144;
    private const int InnerForwardX = 176;
    private const int OuterForwardX = 208;

    // Мост — «пробка»: машин в потоке заметно больше, чем на других трассах (полос четыре — объехать есть где).
    private const double OncomingJamChance = 0.5;
    private const double ForwardJamChance = 0.55;

    public override Track Id => Track.Bridge;
    public override bool IsAvailable => true;

    public override TrackAppearance Appearance => new()
    {
        Theme = "bridge",
        TrafficTextures = [new("truck.png", true), new("mazda.png", true), new("toyota.png", false)],
        ObstacleTextures =
        [
            "bridge/objects/boxes_01.png",
            "bridge/objects/pallet_01.png",
            "bridge/objects/pothole_01.png",
            "bridge/objects/pothole_02.png",
        ],
        MovingBackground = new("ship_01.png", X: 10, Height: 112, Speed: 24),
    };

    internal override TrackLayout CreateLayout(Track track, int trackPieces) => new()
    {
        Track = track,
        TrackPieces = trackPieces,
        RoadLeft = 98,
        RoadRight = 222,
        PlayerStartX = InnerForwardX,
        FinishStripeY = 78,
        MudSprite = null,
        Lanes =
        [
            new(OuterOncomingX, RaceRules.OncomingLaneSpeed, OncomingJamChance, RaceRules.FirstOncomingTrafficPiece),
            new(InnerOncomingX, RaceRules.OncomingLaneSpeed, OncomingJamChance, RaceRules.FirstOncomingTrafficPiece),
            new(InnerForwardX, RaceRules.SlowLaneSpeed, ForwardJamChance, RaceRules.FirstForwardTrafficPiece),
            new(OuterForwardX, RaceRules.FastLaneSpeed, ForwardJamChance, RaceRules.FirstForwardTrafficPiece),
        ],
        TrafficSprites = [new(26, 64), new(17, 40), new(23, 40)],
        Obstacles =
        [
            // упавшие с грузовиков коробки и палеты — замедление; ямы — занос
            new(new SpriteSize(25, 24), 3, [new(OuterOncomingX), new(OuterForwardX)]),
            new(new SpriteSize(30, 30), 3, [new(OuterOncomingX), new(OuterForwardX)]),
            new(new SpriteSize(29, 18), 3, [new(OuterOncomingX), new(InnerForwardX)], IsSlippery: true),
            new(new SpriteSize(33, 24), 3, [new(InnerOncomingX), new(OuterForwardX)], IsSlippery: true),
        ],
    };
}

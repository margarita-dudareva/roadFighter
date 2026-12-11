using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

internal sealed class BridgeTrackProfile : TrackProfile
{
    private const int OuterOncomingX = 112;
    private const int InnerOncomingX = 144;
    private const int InnerForwardX = 176;
    private const int OuterForwardX = 208;

    public override Track Id => Track.Bridge;
    public override bool IsAvailable => true;

    public override TrackAppearance Appearance => new()
    {
        Theme = "bridge",
        TrafficTextures = [new(" truck.png", true), new("mazda.png", true), new("toyota.png", false)],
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
            new(OuterOncomingX, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
            new(InnerOncomingX, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
            new(InnerForwardX, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
            new(OuterForwardX, RaceRules.FastLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
        ],
        TrafficSprites = [new(26, 64), new(17, 40), new(23, 40)],
        Obstacles =
        [
            new(new SpriteSize(25, 24), 3, [new(OuterOncomingX), new(OuterForwardX)]),
            new(new SpriteSize(30, 30), 3, [new(OuterOncomingX), new(OuterForwardX)]),
            new(new SpriteSize(29, 18), 3, [new(OuterOncomingX), new(InnerForwardX)]),
            new(new SpriteSize(33, 24), 3, [new(InnerOncomingX), new(OuterForwardX)]),
        ],
    };
}

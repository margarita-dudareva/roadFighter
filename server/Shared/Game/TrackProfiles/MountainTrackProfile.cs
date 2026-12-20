using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>
/// Трасса 5 «Горная дорога»: гололёд (занос), сугробы (замедление), козы перебегают дорогу
/// (замедление и штраф), снежный ком катится поперёк дороги со склона (закручивает), обвал на правую полосу
/// — за 170 px до него стоит знак «камнепад».
/// Все X — в пикселях половины экрана (320 px): центры полос и края дороги сняты с картинки трассы.
/// <see cref="TrackProfile.Appearance"/> — картинки (нужны только клиенту), <c>CreateLayout</c> — геометрия,
/// поток и препятствия, по которым и сервер, и клиент строят один и тот же заезд из seed.
/// </summary>
internal sealed class MountainTrackProfile : TrackProfile
{
    private const int RoadLeft = 114;
    private const int RoadRight = 206;
    private const int OncomingX = 129;
    private const int InnerForwardX = 160;
    private const int OuterForwardX = 191;
    private const int SnowballStartX = 244;

    public override Track Id => Track.Mountain;
    public override bool IsAvailable => true;

    public override TrackAppearance Appearance => new()
    {
        Theme = "mountain",
        TrafficTextures = [new("jeep.png", true), new("taxo.png", true), new("volkswagen.png", true)],
        DecorMinPerPiece = 5,
        DecorMaxPerPiece = 9,
        DecorTextures =
        [
            ("chalet_01.png", DecorKind.House, 72),
            ("mountain_ledge_01.png", DecorKind.House, 82),
            ("roadside_snowbank_01.png", DecorKind.Bush, 30),
            ("snow_pine_01.png", DecorKind.Tree, 59),
            ("snowy_rocks_01.png", DecorKind.Bush, 36),
        ],
        ObstacleTextures =
        [
            "mountain/objects/obstacles/ice_patch_01.png",
            "mountain/objects/obstacles/ice_puddle_01.png",
            "mountain/objects/obstacles/goat_run_01.png",
            "mountain/objects/obstacles/snowdrift_01.png",
            "mountain/objects/obstacles/snowball_01.png",
        ],
        ObstacleLauncher = new("obstacles/avalanche_edge_01.png", Height: 104, OffsetX: 33, OffsetY: 10),
        // знак «камнепад» на правой обочине — за 170 px до места обвала, чтобы успеть уйти с правой полосы
        LauncherWarning = new("rockfall_sign.png", X: RoadRight + 12, Height: 20, Ahead: 170),
        CrossingSpriteFacesLeft = true,
    };

    internal override TrackLayout CreateLayout(Track track, int trackPieces)
    {
        ObstaclePlacement[] lanes = [new(OncomingX), new(InnerForwardX), new(OuterForwardX)];
        ObstaclePlacement[] goatCrossings = [new(RoadLeft - 16, RoadRight + 16), new(RoadRight + 16, RoadLeft - 16)];

        return new TrackLayout
        {
            Track = track,
            TrackPieces = trackPieces,
            RoadLeft = RoadLeft,
            RoadRight = RoadRight,
            PlayerStartX = InnerForwardX,
            FinishStripeY = 82,
            MudSprite = null,
            Lanes =
            [
                new(OncomingX, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
                new(InnerForwardX, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
                new(OuterForwardX, RaceRules.FastLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
            ],
            TrafficSprites = [new(21, 40), new(20, 40), new(22, 40)],
            Obstacles =
            [
                new(new SpriteSize(30, 24), 2, lanes, IsSlippery: true),
                new(new SpriteSize(31, 22), 2, lanes, IsSlippery: true),
                new(new SpriteSize(24, 24), 3, goatCrossings, CrossingSpeed: 95f, ScorePenalty: 100, CoinPenalty: RaceRules.CoinPenalty),
                new(new SpriteSize(39, 28), 2, lanes),
                new(new SpriteSize(29, 26), 3, [new(SnowballStartX, RoadLeft - 25, ObstacleMotion.Rolling)],
                    CrossingSpeed: 175f, SpinsCar: true),
            ],
        };
    }
}

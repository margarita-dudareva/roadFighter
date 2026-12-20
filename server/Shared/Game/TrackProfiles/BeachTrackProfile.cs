using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>
/// Трасса 4 «Пляж»: лужи пролитых напитков (занос), камни и кучи песка (замедление), серферы
/// у обочины бросают на дорогу доски (замедление, штраф очков и монет).
/// Все X — в пикселях половины экрана (320 px): центры полос и края дороги сняты с картинки трассы.
/// <see cref="TrackProfile.Appearance"/> — картинки (нужны только клиенту), <c>CreateLayout</c> — геометрия,
/// поток и препятствия, по которым и сервер, и клиент строят один и тот же заезд из seed.
/// </summary>
internal sealed class BeachTrackProfile : TrackProfile
{
    private const int OncomingX = 143;
    private const int ForwardX = 177;
    private const int SurferX = 224;
    private const float ThrowSpeed = 135f;
    private const int SurfboardScorePenalty = 100;

    public override Track Id => Track.Beach;
    public override bool IsAvailable => true;

    public override TrackAppearance Appearance => new()
    {
        Theme = "beach",
        TrafficTextures = [new("audi.png", true), new("dodge.png", true), new("lambo.png", true)],
        DecorRightOnly = true,
        DecorRightMinX = 248,
        DecorMinPerPiece = 4,
        DecorMaxPerPiece = 7,
        DecorTextures =
        [
            ("beach_lounger_01.png", DecorKind.Bush, 34),
            ("beach_lounger_person_01.png", DecorKind.Bush, 38),
            ("beach_stall_01.png", DecorKind.House, 58),
            ("changing_cabin_01.png", DecorKind.House, 54),
            ("surf_kiosk_01.png", DecorKind.House, 56),
            ("umbrella_01.png", DecorKind.Tree, 45),
        ],
        ObstacleLauncher = new("surfer_thrower_01.png", 42),
        ObstacleTextures =
        [
            "beach/objects/obstacles/drink_puddle_02.png",
            "beach/objects/obstacles/drink_puddle_03.png",
            "beach/objects/obstacles/rocks_group_01.png",
            "beach/objects/obstacles/sand_pile_01.png",
            "beach/objects/obstacles/sand_pile_02.png",
            "beach/objects/obstacles/surfboard_01.png",
            "beach/objects/obstacles/surfboard_02.png",
            "beach/objects/obstacles/surfboard_03.png",
        ],
    };

    internal override TrackLayout CreateLayout(Track track, int trackPieces)
    {
        ObstaclePlacement[] lanes = [new(OncomingX), new(ForwardX)];
        ObstaclePlacement[] throws = [new(SurferX, OncomingX, ObstacleMotion.Thrown), new(SurferX, ForwardX, ObstacleMotion.Thrown)];

        return new TrackLayout
        {
            Track = track,
            TrackPieces = trackPieces,
            RoadLeft = 126,
            RoadRight = 194,
            PlayerStartX = ForwardX,
            FinishStripeY = 91,
            MudSprite = null,
            Lanes =
            [
                new(OncomingX, RaceRules.OncomingLaneSpeed, RaceRules.OncomingTrafficChance, RaceRules.FirstOncomingTrafficPiece),
                new(ForwardX, RaceRules.SlowLaneSpeed, RaceRules.ForwardTrafficChance, RaceRules.FirstForwardTrafficPiece),
            ],
            TrafficSprites = [new(22, 40), new(21, 40), new(20, 40)],
            Obstacles =
            [
                // лужи пролитых напитков — занос; камни и кучи песка — замедление
                new(new SpriteSize(31, 18), 2, lanes, IsSlippery: true),
                new(new SpriteSize(30, 18), 2, lanes, IsSlippery: true),
                new(new SpriteSize(30, 20), 2, lanes),
                new(new SpriteSize(33, 18), 2, lanes),
                new(new SpriteSize(31, 20), 2, lanes),
                new(new SpriteSize(12, 28), 1, throws, CrossingSpeed: ThrowSpeed, ScorePenalty: SurfboardScorePenalty, CoinPenalty: RaceRules.CoinPenalty),
                new(new SpriteSize(12, 28), 1, throws, CrossingSpeed: ThrowSpeed, ScorePenalty: SurfboardScorePenalty, CoinPenalty: RaceRules.CoinPenalty),
                new(new SpriteSize(12, 28), 1, throws, CrossingSpeed: ThrowSpeed, ScorePenalty: SurfboardScorePenalty, CoinPenalty: RaceRules.CoinPenalty),
            ],
        };
    }
}

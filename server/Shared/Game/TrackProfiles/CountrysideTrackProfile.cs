using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>
/// Трасса 6 «Сельская местность» — погоня: оба игрока на одной общей дороге, сзади волк
/// на тракторе. Он таранит заднюю машину; стога, куры и заглохшие тракторы тормозят — и волка тоже: после
/// 20 его столкновений погоня выиграна. Финиша нет, открывается после финиша на 5 других трассах.
/// Все X — в пикселях половины экрана (320 px): центры полос и края дороги сняты с картинки трассы.
/// <see cref="TrackProfile.Appearance"/> — картинки (нужны только клиенту), <c>CreateLayout</c> — геометрия,
/// поток и препятствия, по которым и сервер, и клиент строят один и тот же заезд из seed.
/// </summary>
internal sealed class CountrysideTrackProfile : TrackProfile
{
    private const int RoadLeft = 111;
    private const int RoadRight = 209;
    private const int LeftLane = 131;
    private const int RightLane = 189;

    public override Track Id => Track.Countryside;
    public override bool IsAvailable => true;
    public override TrackAppearance Appearance => new()
    {
        Theme = "countryside",
        // кадры построены из wolf.png скриптом tools/art/make_all.py (катятся колёса; кадр удара — звёзды)
        WolfFrames = ["wolf_01.png", "wolf_02.png", "wolf_03.png", "wolf_04.png"],
        WolfHitTexture = "wolf_hit.png",
        DecorLeftMaxX = 95,
        DecorRightMinX = 225,
        DecorMinPerPiece = 4,
        DecorMaxPerPiece = 6,
        DecorTextures =
        [
            ("barn_01.png", DecorKind.House, 66),
            ("toolshed_01.png", DecorKind.House, 45),
            ("cow_01.png", DecorKind.Bush, 34),
            ("sheep_01.png", DecorKind.Bush, 27),
        ],
        ObstacleTextures =
        [
            "countryside/objects/obstacles/egg_spill_02.png",
            "countryside/objects/obstacles/hay_bale_small_01.png",
            "countryside/objects/obstacles/hay_bale_large_01.png",
            "countryside/objects/obstacles/haystack_01.png",
            "countryside/objects/obstacles/chicken_run_01.png",
            "countryside/cars/tractor_01.png",
        ],
    };

    internal override TrackLayout CreateLayout(Track track, int trackPieces)
    {
        ObstaclePlacement[] positions = [new(LeftLane), new(160), new(RightLane)];
        return new TrackLayout
        {
            Track = track,
            TrackPieces = trackPieces,
            RoadLeft = RoadLeft,
            RoadRight = RoadRight,
            PlayerStartX = RightLane,
            FinishStripeY = 0,
            MudSprite = null,
            WolfHitsToFinish = 20,
            Lanes = [new(RightLane, 0, 0, 0), new(LeftLane, 0, 0, 0)],
            Obstacles =
            [
                new(new SpriteSize(25, 18), 1, positions, IsSlippery: true),
                new(new SpriteSize(27, 21), 1, positions),
                new(new SpriteSize(29, 25), 1, positions),
                new(new SpriteSize(32, 29), 1, positions),
                new(new SpriteSize(19, 17), 1, [new(RoadLeft - 12, RoadRight + 12), new(RoadRight + 12, RoadLeft - 12)],
                    CrossingSpeed: 90),
                // заглохший трактор на полосе: как стог — удар тормозит; волку засчитывается столкновение
                new(new SpriteSize(22, 35), 1, [new(LeftLane), new(RightLane)]),
            ],
        };
    }
}

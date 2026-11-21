using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

internal static class TrackProfiles
{
    private const int ForestTreeHeight = TrackConfig.TreeHeight * 4 / 5;

    public static bool IsAvailable(Track track) => track is Track.Suburbs or Track.Forest;

    public static TrackConfig Create(Track track, int seed) => track switch
    {
        Track.Forest => new TrackConfig
        {
            Theme = "forest",
            StartTexture = "lesnaya_start_640x720.png",
            TrackTexture = "Пиксельная дорога сквозь густую траву.png",
            FinishTexture = "lesnaya_finish_640x720.png",
            RoadLeft = 126,
            RoadRight = 194,
            PlayerStartX = 177,
            FinishStripeY = 18,
            EndTileRoadEdges = (269f, 384f),
            Lanes =
            [
                new(143, TrackConfig.OncomingLaneSpeed, TrackConfig.OncomingTrafficChance, TrackConfig.FirstOncomingTrafficPiece),
                new(177, TrackConfig.SlowLaneSpeed, TrackConfig.ForwardTrafficChance, TrackConfig.FirstForwardTrafficPiece)
            ],
            DecorTextures =
            [
                ("Уютная избушка с мшистой крышей.png", DecorKind.House, TrackConfig.HouseHeight * 4 / 5),
                ("Детализированное пиксельное хвойное дерево.png", DecorKind.Tree, ForestTreeHeight),
                ("Пиксельная ель с пышной хвоей.png", DecorKind.Tree, ForestTreeHeight),
                ("Пиксельная крона с ветвями.png", DecorKind.Tree, ForestTreeHeight / 2),
                ("Пиксельный древний дуб с мхом.png", DecorKind.Tree, ForestTreeHeight),
                ("Пышное пиксельное дерево на прозрачном фоне.png", DecorKind.Tree, ForestTreeHeight),
                ("Пиксельный куст с красными ягодами.png", DecorKind.Bush, TrackConfig.BushHeight),
                ("Пиксельный куст с черникой.png", DecorKind.Bush, TrackConfig.BushHeight),
                ("Мшистый полый поваленный ствол.png", DecorKind.Bush, 21)
            ],
            TrafficTextures =
            [
                new("bolide.png", false),
                new("mersedes.png", true),
                new("quadbike.png", true, Height: TrackConfig.CarHeight * 2 / 3)
            ],
            MudTheme = "suburbs",
            Seed = seed
        },
        _ => new TrackConfig { Seed = seed }
    };

    public static Uri TextureUri(TrackConfig config, string file) =>
        new($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/track/{file}");
}

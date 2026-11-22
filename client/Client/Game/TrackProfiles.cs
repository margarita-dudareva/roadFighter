using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>Вид каждой трассы: картинки, декор и машины. Логику трассы берёт из <see cref="TrackLayout"/>.</summary>
internal static class TrackProfiles
{
    private const int ForestTreeHeight = TrackConfig.TreeHeight * 4 / 5;

    public static bool IsAvailable(Track track) => TrackLayout.IsAvailable(track);

    /// <param name="trackPieces">Длина трассы от сервера (RaceStarted); по умолчанию — обычная.</param>
    public static TrackConfig Create(Track track, int seed, int? trackPieces = null)
    {
        var layout = TrackLayout.For(track, trackPieces);
        return track switch
        {
            Track.Forest => new TrackConfig
            {
                Layout = layout,
                Theme = "forest",
                StartTexture = "lesnaya_start_640x720.png",
                TrackTexture = "Пиксельная дорога сквозь густую траву.png",
                FinishTexture = "lesnaya_finish_640x720.png",
                EndTileRoadEdges = (269f, 384f),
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
                TrafficTextures = [new("bolide.png", false), new("mersedes.png", true), new("quadbike.png", true)],
                MudTheme = "suburbs",
                ObstacleTextures = ["forest/cars/loggingtruck.png"],
                Seed = seed
            },
            _ => new TrackConfig { Layout = layout, Seed = seed }
        };
    }

    public static Uri TextureUri(TrackConfig config, string file) =>
        new($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/track/{file}");
}

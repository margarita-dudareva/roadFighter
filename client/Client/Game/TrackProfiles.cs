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
                StartTexture = "start.png",
                TrackTexture = "track.png",
                FinishTexture = "finish.png",
                EndTileRoadEdges = (269f, 384f),
                DecorTextures =
                [
                    ("hut.png", DecorKind.House, TrackConfig.HouseHeight * 4 / 5),
                    ("tree.png", DecorKind.Tree, ForestTreeHeight),
                    ("tree2.png", DecorKind.Tree, ForestTreeHeight),
                    ("bush2.png", DecorKind.Tree, ForestTreeHeight / 2),
                    ("bush.png", DecorKind.Tree, ForestTreeHeight),
                    ("tree3.png", DecorKind.Tree, ForestTreeHeight),
                    ("bush3.png", DecorKind.Bush, TrackConfig.BushHeight),
                    ("bush4.png", DecorKind.Bush, TrackConfig.BushHeight),
                    ("beam.png", DecorKind.Bush, 21)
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

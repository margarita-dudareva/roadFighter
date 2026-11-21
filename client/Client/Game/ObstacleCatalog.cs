namespace RoadFighter.Client.Game;

internal readonly record struct ObstaclePlacement(int StartX, int? EndX = null);

internal sealed record ObstacleDefinition(
    string TexturePath, int Height, int Count,
    IReadOnlyList<ObstaclePlacement> Placements, float CrossingSpeed = 0);

internal static class ObstacleCatalog
{
    public static IReadOnlyList<ObstacleDefinition> ForTrack(TrackConfig config) => config.Theme switch
    {
        "suburbs" =>
        [
            new("suburbs/objects/obstacles/accident.png", 62, config.AccidentCount,
                [new(config.LeftAccidentX), new(config.RoadRight)]),
            new("suburbs/objects/obstacles/human.png", 18, config.PedestrianCount,
                [new(config.RoadLeft - 9, config.RoadRight + 9),
                 new(config.RoadRight + 9, config.RoadLeft - 9)],
                CrossingSpeed: 77f)
        ],
        "forest" =>
        [
            // Часть увеличенного спрайта заходит на обочину, на дороге занята половина правой полосы.
            new("forest/cars/loggingtruck.png", 94, 5, [new(config.RoadRight - 6)])
        ],
        _ => []
    };
}

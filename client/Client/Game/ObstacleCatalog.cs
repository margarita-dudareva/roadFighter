namespace RoadFighter.Client.Game;

internal enum ObstacleEffect
{
    Skid,
    Slowdown
}

internal readonly record struct ObstaclePlacement(int StartX, int? EndX = null);

internal sealed record ObstacleDefinition(
    string Texture, int Height, ObstacleEffect Effect, int Count,
    IReadOnlyList<ObstaclePlacement> Placements, float CrossingSpeed = 0);

internal static class ObstacleCatalog
{
    public static IReadOnlyList<ObstacleDefinition> ForTrack(TrackConfig config) => config.Theme switch
    {
        "suburbs" =>
        [
            new("puddle_of_oil.png", 22, ObstacleEffect.Skid, config.OilPuddleCount,
                [new(TrackConfig.ForwardLaneLeftX), new(TrackConfig.ForwardLaneDividerX), new(TrackConfig.ForwardLaneRightX)]),
            new("accident.png", 62, ObstacleEffect.Slowdown, config.AccidentCount,
                [new(TrackConfig.OncomingLaneDividerX), new(TrackConfig.AsphaltRight)]),
            new("human.png", 18, ObstacleEffect.Slowdown, config.PedestrianCount,
                [new(TrackConfig.LeftShoulderX, TrackConfig.RightShoulderX),
                 new(TrackConfig.RightShoulderX, TrackConfig.LeftShoulderX)],
                CrossingSpeed: 77f)
        ],
        _ => []
    };
}

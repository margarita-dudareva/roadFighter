namespace RoadFighter.Client.Game;

internal enum ObstacleEffect
{
    Skid
}

internal sealed record ObstacleDefinition(string Texture, int Height, ObstacleEffect Effect);

internal static class ObstacleCatalog
{
    private static readonly IReadOnlyList<ObstacleDefinition> Suburbs =
    [
        new("puddle_of_oil.png", 22, ObstacleEffect.Skid)
    ];

    public static IReadOnlyList<ObstacleDefinition> ForTheme(string theme) => theme switch
    {
        "suburbs" => Suburbs,
        _ => []
    };
}

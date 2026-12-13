namespace RoadFighter.Shared.Game;

/// <summary>
/// Мир одного заезда: трасса, поток машин, грязь и препятствия. Строится детерминированно из трассы и seed,
/// поэтому у сервера и у клиентов он одинаковый.
/// </summary>
public sealed class RaceWorld
{
    public RaceWorld(TrackLayout layout, int seed)
    {
        Layout = layout;
        Seed = seed;
        Traffic = new TrafficSpawner(layout, seed);
        Mud = new MudSpawner(layout, seed);
        Obstacles = layout.HasWolfChase ? [] : ObstacleSpawner.Generate(layout, seed);
    }

    public TrackLayout Layout { get; }
    public int Seed { get; }
    public TrafficSpawner Traffic { get; }
    public MudSpawner Mud { get; }
    public IReadOnlyList<RaceObstacle> Obstacles { get; }
}

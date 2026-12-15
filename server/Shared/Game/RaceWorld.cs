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
        Coins = CoinSpawner.Generate(layout, seed, Obstacles);

        // Болид: когда (по времени заезда машины) и в какой попутной полосе он выедет — одинаково у всех.
        var rng = new Random(unchecked(seed * 73856093 ^ 0x1B873593));
        // В погоне болида нет: там другой экран, и бесконечная дорога — не гонка на время.
        BolideSpawnTime = layout.HasWolfChase ? float.PositiveInfinity : RaceRules.BolideSpawnMinSeconds
            + (float)rng.NextDouble() * (RaceRules.BolideSpawnMaxSeconds - RaceRules.BolideSpawnMinSeconds);
        var forward = layout.Lanes.Where(lane => lane.Speed > 0).Select(lane => lane.X).ToArray();
        BolideX = forward.Length > 0 ? forward[rng.Next(forward.Length)] : layout.PlayerStartX;
    }

    public TrackLayout Layout { get; }
    public int Seed { get; }
    public TrafficSpawner Traffic { get; }
    public MudSpawner Mud { get; }
    public IReadOnlyList<RaceObstacle> Obstacles { get; }
    /// <summary>Монеты, отсортированные по WorldY. Каждая машина собирает их сама — у каждой свой набор взятых.</summary>
    public IReadOnlyList<RaceCoin> Coins { get; }
    /// <summary>Время заезда машины, когда за ней появляется болид.</summary>
    public float BolideSpawnTime { get; }
    /// <summary>X центра полосы, по которой едет болид.</summary>
    public int BolideX { get; }
}

namespace RoadFighter.Shared.Game;

/// <summary>Монета на трассе. X — центр, WorldY — мировая координата нижнего края (растёт вверх по трассе).</summary>
public readonly record struct RaceCoin(int Id, int X, int WorldY);

/// <summary>
/// Детерминированная расстановка монет: только seed и трасса решают, где лежат монеты, поэтому у сервера
/// и у клиентов они одинаковые. Монеты лежат цепочками по несколько штук вдоль полосы и не попадают
/// на неподвижные препятствия. На бесконечной дороге погони монет нет.
/// </summary>
public static class CoinSpawner
{
    public static RaceCoin[] Generate(TrackLayout layout, int seed, IReadOnlyList<RaceObstacle> obstacles)
    {
        if (layout.HasWolfChase || layout.Lanes.Count == 0)
            return [];

        var coins = new List<RaceCoin>();
        for (var piece = RaceRules.FirstCoinPiece; piece <= layout.TrackPieces - 2; piece++)
        {
            // своя «соль», чтобы монеты не повторяли расстановку машин, грязи и декора этого куска
            var rng = new Random(unchecked(seed * 73856093 ^ piece * 19349663 ^ 0x2C1B3C6D));
            if (rng.NextDouble() >= RaceRules.CoinRowChance)
                continue;

            var lane = layout.Lanes[rng.Next(layout.Lanes.Count)];
            var length = rng.Next(RaceRules.CoinRowMin, RaceRules.CoinRowMax + 1);
            var rowHeight = (length - 1) * RaceRules.CoinSpacing + RaceRules.CoinSize;
            var bottom = piece * RaceRules.PieceHeight + rng.Next(RaceRules.PieceHeight - rowHeight);
            if (HitsStaticObstacle(lane.X, bottom, rowHeight, obstacles))
                continue;

            for (var i = 0; i < length; i++)
                coins.Add(new RaceCoin(coins.Count, lane.X, bottom + i * RaceRules.CoinSpacing));
        }
        return coins.ToArray();
    }

    /// <summary>Пересекает ли цепочка монет неподвижное препятствие (по его стартовому месту, с запасом в 20 px).</summary>
    private static bool HitsStaticObstacle(int x, int bottom, int height, IReadOnlyList<RaceObstacle> obstacles)
    {
        const int margin = 20;
        foreach (var obstacle in obstacles)
        {
            if (obstacle.Placement.EndX.HasValue)
                continue; // пешеходы и брошенные предметы движутся — монеты им не мешают

            var halfWidth = (obstacle.Size.Width + RaceRules.CoinSize) / 2f;
            if (Math.Abs(obstacle.Placement.StartX - x) < halfWidth
                && bottom < obstacle.WorldY + obstacle.Size.Height + margin
                && obstacle.WorldY < bottom + height + margin)
                return true;
        }
        return false;
    }
}

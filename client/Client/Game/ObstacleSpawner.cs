namespace RoadFighter.Client.Game;

internal readonly record struct ObstacleSpriteInfo(int Width, int Height, ObstacleDefinition Definition);

/// <summary>WorldY — мировая координата нижнего края препятствия, растёт вверх по трассе.</summary>
internal readonly record struct RaceObstacle(int Sprite, int WorldY, ObstacleSpriteInfo Info, ObstaclePlacement Placement)
{
    private const int CrossingStartAhead = 200;
    private const int CarFront = TrackConfig.ScreenHeight - TrackConfig.CarScreenY;

    public float AdvanceX(float x, float previousDistance, float distance, float dt)
    {
        if (Placement.EndX is not { } endX)
            return x;

        var crossingStart = WorldY - CarFront - CrossingStartAhead;
        var crossingTime = dt;
        if (x == Placement.StartX && previousDistance < crossingStart)
        {
            if (distance <= crossingStart)
                return x;

            crossingTime *= (distance - crossingStart) / (distance - previousDistance);
        }

        var movement = Info.Definition.CrossingSpeed * crossingTime;
        return endX > Placement.StartX ? Math.Min(endX, x + movement) : Math.Max(endX, x - movement);
    }

    public bool IntersectsCar(float previousX, float previousDistance, float carX, float distance,
        float previousObstacleX, float obstacleX)
    {
        // Проверяем движение машины относительно препятствия за весь кадр.
        var halfWidth = (Info.Width + TrackConfig.CarWidth) / 2f;
        var carRear = CarFront - TrackConfig.CarHeight;
        float entry = 0, exit = 1;

        return IntersectsAxis(previousX - previousObstacleX, carX - obstacleX, -halfWidth, halfWidth, ref entry, ref exit)
            && IntersectsAxis(previousDistance, distance, WorldY - CarFront, WorldY + Info.Height - carRear, ref entry, ref exit);
    }

    private static bool IntersectsAxis(float from, float to, float min, float max, ref float entry, ref float exit)
    {
        var movement = to - from;
        if (movement == 0)
            return min < from && from < max;

        var first = (min - from) / movement;
        var last = (max - from) / movement;
        entry = Math.Max(entry, Math.Min(first, last));
        exit = Math.Min(exit, Math.Max(first, last));
        return entry < exit;
    }
}

internal sealed class ObstaclePositions(IReadOnlyList<RaceObstacle> obstacles)
{
    private readonly float[] _positions = new float[obstacles.Count];

    public IReadOnlyList<RaceObstacle> Obstacles { get; } = obstacles;
    public float this[int index] => _positions[index];

    public void Reset()
    {
        for (var i = 0; i < Obstacles.Count; i++)
            _positions[i] = Obstacles[i].Placement.StartX;
    }

    public float Advance(int index, float previousDistance, float distance, float dt) =>
        _positions[index] = Obstacles[index].AdvanceX(_positions[index], previousDistance, distance, dt);
}

internal static class ObstacleSpawner
{
    public static RaceObstacle[] Generate(TrackConfig config, IReadOnlyList<ObstacleSpriteInfo> sprites, int seed)
    {
        var enabled = sprites.Select((info, index) => (Info: info, Index: index))
            .Where(sprite => sprite.Info.Definition.Count > 0)
            .ToArray();
        var count = enabled.Sum(sprite => sprite.Info.Definition.Count);
        if (count == 0)
            return [];

        var start = TrackConfig.PieceHeight;
        var length = (config.TrackPieces - 2) * TrackConfig.PieceHeight;
        if (length / count < enabled.Max(sprite => sprite.Info.Height))
            throw new ArgumentException("На трассе недостаточно места для заданного количества препятствий.", nameof(config));

        var random = new Random(seed);
        var spriteIndices = enabled
            .SelectMany(sprite => Enumerable.Repeat(sprite.Index, sprite.Info.Definition.Count))
            .ToArray();
        random.Shuffle(spriteIndices);
        var obstacles = new RaceObstacle[count];
        for (var i = 0; i < count; i++)
        {
            var sprite = spriteIndices[i];
            var info = sprites[sprite];

            // Отступы между препятствиями оставляют место для манёвра.
            var sectionStart = start + i * length / count;
            var sectionEnd = start + (i + 1) * length / count;
            var padding = (sectionEnd - sectionStart - info.Height) / 8;
            var worldY = random.Next(sectionStart + padding, sectionEnd - info.Height - padding + 1);
            var placements = info.Definition.Placements;
            var placement = placements[random.Next(placements.Count)];
            obstacles[i] = new RaceObstacle(sprite, worldY, info, placement);
        }
        return obstacles;
    }
}

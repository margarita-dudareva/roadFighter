namespace RoadFighter.Shared.Game;

/// <summary>
/// Препятствие на трассе. <see cref="Kind"/> — индекс в <see cref="TrackLayout.Obstacles"/> (по нему клиент выбирает картинку),
/// WorldY — мировая координата нижнего края, растёт вверх по трассе.
/// </summary>
public readonly record struct RaceObstacle(int Kind, int WorldY, SpriteSize Size, ObstaclePlacement Placement, float CrossingSpeed)
{
    /// <summary>Пешеход начинает переходить дорогу, когда до машины остаётся столько пикселей.</summary>
    private const int CrossingStartAhead = 200;
    private const int CarFront = RaceRules.ScreenHeight - RaceRules.CarScreenY;

    /// <summary>Новое положение препятствия за кадр: переходящее дорогу двигается, когда к нему подъезжает машина.</summary>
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

        var movement = CrossingSpeed * crossingTime;
        return endX > Placement.StartX ? Math.Min(endX, x + movement) : Math.Max(endX, x - movement);
    }

    /// <summary>Перешёл ли пешеход дорогу целиком (тогда его больше нет на трассе).</summary>
    public bool IsGone(float x) => x == Placement.EndX;

    /// <summary>Пересеклась ли машина с препятствием за кадр (проверяется движение целиком, а не только конечная точка).</summary>
    public bool IntersectsCar(float previousX, float previousDistance, float carX, float distance,
        float previousObstacleX, float obstacleX)
    {
        var halfWidth = (Size.Width + RaceRules.CarWidth) / 2f;
        var carRear = CarFront - RaceRules.CarHeight;
        float entry = 0, exit = 1;

        return IntersectsAxis(previousX - previousObstacleX, carX - obstacleX, -halfWidth, halfWidth, ref entry, ref exit)
            && IntersectsAxis(previousDistance, distance, WorldY - CarFront, WorldY + Size.Height - carRear, ref entry, ref exit);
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

public static class ObstacleSpawner
{
    /// <summary>Препятствия заезда: трасса делится на равные участки, в каждом — одно препятствие на случайном месте.</summary>
    public static RaceObstacle[] Generate(TrackLayout layout, int seed)
    {
        var definitions = layout.Obstacles;
        var count = definitions.Sum(d => d.Count);
        if (count == 0)
            return [];

        const int start = RaceRules.PieceHeight;
        var length = (layout.TrackPieces - 2) * RaceRules.PieceHeight;
        var maxHeight = definitions.Where(d => d.Count > 0).Max(d => d.Size.Height);
        if (length / count < maxHeight)
            return []; // короткая трасса (в тестах) — препятствия не помещаются

        var random = new Random(seed);
        var kinds = definitions
            .SelectMany((definition, index) => Enumerable.Repeat(index, definition.Count))
            .ToArray();
        random.Shuffle(kinds);

        var obstacles = new RaceObstacle[count];
        for (var i = 0; i < count; i++)
        {
            var definition = definitions[kinds[i]];
            var height = definition.Size.Height;

            // Отступы между препятствиями оставляют место для манёвра.
            var sectionStart = start + i * length / count;
            var sectionEnd = start + (i + 1) * length / count;
            var padding = (sectionEnd - sectionStart - height) / 8;
            var worldY = random.Next(sectionStart + padding, sectionEnd - height - padding + 1);
            var placement = definition.Placements[random.Next(definition.Placements.Count)];
            obstacles[i] = new RaceObstacle(kinds[i], worldY, definition.Size, placement, definition.CrossingSpeed);
        }
        return obstacles;
    }
}

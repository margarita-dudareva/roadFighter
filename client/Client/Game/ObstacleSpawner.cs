namespace RoadFighter.Client.Game;

internal readonly record struct ObstacleSpriteInfo(int Width, int Height, ObstacleEffect Effect);

/// <summary>WorldY — мировая координата нижнего края препятствия, растёт вверх по трассе.</summary>
internal readonly record struct RaceObstacle(int Sprite, int CenterX, int WorldY, ObstacleSpriteInfo Info)
{
    public bool IntersectsCar(float previousX, float previousDistance, float carX, float distance)
    {
        // Расширяем препятствие на размеры машины и проверяем весь путь за кадр.
        var halfWidth = (Info.Width + TrackConfig.CarWidth) / 2f;
        var carFront = TrackConfig.ScreenHeight - TrackConfig.CarScreenY;
        var carRear = carFront - TrackConfig.CarHeight;
        float entry = 0, exit = 1;

        return IntersectsAxis(previousX, carX, CenterX - halfWidth, CenterX + halfWidth, ref entry, ref exit)
            && IntersectsAxis(previousDistance, distance, WorldY - carFront, WorldY + Info.Height - carRear, ref entry, ref exit);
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

internal static class ObstacleSpawner
{
    private static readonly int[] LaneCenters =
        [TrackConfig.ForwardLaneLeftX, TrackConfig.ForwardLaneDividerX, TrackConfig.ForwardLaneRightX];

    public static RaceObstacle[] Generate(TrackConfig config, IReadOnlyList<ObstacleSpriteInfo> sprites, int seed)
    {
        var count = config.ObstacleCount;
        if (count <= 0 || sprites.Count == 0)
            return [];

        var start = TrackConfig.PieceHeight;
        var length = (config.TrackPieces - 2) * TrackConfig.PieceHeight;
        if (length / count < sprites.Max(sprite => sprite.Height))
            throw new ArgumentException("На трассе недостаточно места для заданного количества препятствий.", nameof(config));

        var random = new Random(seed);
        var obstacles = new RaceObstacle[count];
        for (var i = 0; i < count; i++)
        {
            var sprite = random.Next(sprites.Count);
            var info = sprites[sprite];

            // По одному препятствию на отрезок с отступом от его краёв, чтобы лужи не сбивались в группы.
            var sectionStart = start + i * length / count;
            var sectionEnd = start + (i + 1) * length / count;
            var padding = (sectionEnd - sectionStart - info.Height) / 8;
            var worldY = random.Next(sectionStart + padding, sectionEnd - info.Height - padding + 1);
            var centerX = LaneCenters[random.Next(LaneCenters.Length)];
            obstacles[i] = new RaceObstacle(sprite, centerX, worldY, info);
        }
        return obstacles;
    }
}

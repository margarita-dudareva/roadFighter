using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>
/// Рисует препятствия из <see cref="RaceWorld.Obstacles"/> и декор у начала их движения (серфер у обочины,
/// край обвала, знак «камнепад»). Где препятствие и задело ли оно машину, считает логика в Shared — здесь только картинка.
/// </summary>
internal sealed class ObstacleRenderer
{
    private readonly Bitmap[] _bitmaps;
    private readonly (Bitmap Bitmap, int OffsetX, int OffsetY)? _launcher;
    private readonly (Bitmap Bitmap, int X, int Ahead)? _warning;
    private readonly bool _crossingSpriteFacesLeft;

    public ObstacleRenderer(TrackConfig config)
    {
        var definitions = config.Layout.Obstacles;
        var textures = config.Appearance.ObstacleTextures;
        _crossingSpriteFacesLeft = config.Appearance.CrossingSpriteFacesLeft;
        if (textures.Length != definitions.Count)
            throw new InvalidOperationException($"Трасса {config.Theme}: картинок препятствий {textures.Length}, а видов в TrackLayout {definitions.Count}.");

        _bitmaps = new Bitmap[definitions.Count];
        for (var i = 0; i < definitions.Count; i++)
            _bitmaps[i] = SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{textures[i]}", definitions[i].Size);

        if (config.Appearance.ObstacleLauncher is { } launcher)
        {
            var bitmap = SpriteLoader.LoadCropped(
                $"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/{launcher.File}", launcher.Height);
            _launcher = (bitmap, launcher.OffsetX, launcher.OffsetY);
        }
        if (config.Appearance.LauncherWarning is { } sign)
        {
            var bitmap = SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/{sign.File}", sign.Height);
            _warning = (bitmap, sign.X, sign.Ahead);
        }
    }

    /// <param name="obstacleX">Текущий X препятствия с данным индексом для машины этой половины экрана.</param>
    public void Draw(DrawingContext context, int offsetX, float distance, IReadOnlyList<RaceObstacle> obstacles, Func<int, float> obstacleX)
    {
        for (var i = 0; i < obstacles.Count; i++)
        {
            var obstacle = obstacles[i];
            var bottom = MathF.Floor(TrackConfig.ScreenHeight + distance - obstacle.WorldY);
            if (obstacle.HasLauncher && _launcher is { } launcher)
                DrawSprite(context, launcher.Bitmap, offsetX + obstacle.Placement.StartX + launcher.OffsetX, bottom + launcher.OffsetY);
            if (obstacle.HasLauncher && _warning is { } warning)
                DrawSprite(context, warning.Bitmap, offsetX + warning.X, bottom + warning.Ahead);

            var x = obstacleX(i);
            if (obstacle.IsGone(x) || obstacle.IsWaitingToLaunch(x))
                continue;

            var bitmap = _bitmaps[obstacle.Kind];
            if (obstacle.Placement.Motion == ObstacleMotion.Rolling)
            {
                var radius = bitmap.PixelSize.Height / 2.0;
                var rotation = (x - obstacle.Placement.StartX) / radius;
                DrawSprite(context, bitmap, offsetX + x, bottom, rotation: rotation);
                continue;
            }

            var mirror = obstacle.Placement.EndX is { } endX
                && (endX < obstacle.Placement.StartX) != _crossingSpriteFacesLeft;
            DrawSprite(context, bitmap, offsetX + x, bottom, mirror);
        }
    }

    /// <summary>Препятствия общей дороги погони: стога, куры, лужи и тракторы на курсе <see cref="WolfChaseCourse"/>.</summary>
    public void DrawChase(DrawingContext context, int offsetX, float cameraDistance, WolfChaseCourse course, float frontDistance)
    {
        var last = course.LastIndex(cameraDistance + TrackConfig.ScreenHeight + 40);
        for (var index = course.FirstIndex(cameraDistance); index <= last; index++)
        {
            var obstacle = course.GetObstacle(index);
            var x = WolfChaseCourse.ObstacleX(obstacle, frontDistance);
            if (obstacle.IsGone(x))
                continue;

            var bottom = MathF.Floor(TrackConfig.ScreenHeight + cameraDistance - obstacle.WorldY);
            var mirror = obstacle.Placement.EndX is { } endX
                && (endX < obstacle.Placement.StartX) != _crossingSpriteFacesLeft;
            DrawSprite(context, _bitmaps[obstacle.Kind], offsetX + x, bottom, mirror);
        }
    }

    private static void DrawSprite(DrawingContext context, Bitmap bitmap, float centerX, float bottom,
        bool mirror = false, double rotation = 0)
    {
        var size = bitmap.PixelSize;
        var top = bottom - size.Height;
        if (top >= TrackConfig.ScreenHeight || bottom <= 0)
            return;

        var bounds = new Rect(Math.Floor(centerX - size.Width / 2.0), top, size.Width, size.Height);
        if (mirror)
        {
            using (context.PushTransform(Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(bounds.X + bounds.Right, 0)))
                context.DrawImage(bitmap, bounds);
        }
        else if (rotation != 0)
        {
            var center = bounds.Center;
            var transform = Matrix.CreateTranslation(-center.X, -center.Y)
                * Matrix.CreateRotation(rotation)
                * Matrix.CreateTranslation(center.X, center.Y);
            using (context.PushTransform(transform))
                context.DrawImage(bitmap, bounds);
        }
        else
        {
            context.DrawImage(bitmap, bounds);
        }
    }
}

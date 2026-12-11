using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>Препятствия трассы (авария, пешеход, лесовоз). Расстановка — из <see cref="RaceWorld.Obstacles"/>, положение пешеходов — у каждой машины своё.</summary>
internal sealed class ObstacleRenderer
{
    private readonly Bitmap[] _bitmaps;

    public ObstacleRenderer(TrackConfig config)
    {
        var definitions = config.Layout.Obstacles;
        var textures = config.Appearance.ObstacleTextures;
        if (textures.Length != definitions.Count)
            throw new InvalidOperationException($"Трасса {config.Theme}: картинок препятствий {textures.Length}, а видов в TrackLayout {definitions.Count}.");

        _bitmaps = new Bitmap[definitions.Count];
        for (var i = 0; i < definitions.Count; i++)
            _bitmaps[i] = SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{textures[i]}", definitions[i].Size);
    }

    /// <param name="obstacleX">Текущий X препятствия с данным индексом для машины этой половины экрана.</param>
    public void Draw(DrawingContext context, int offsetX, float distance, IReadOnlyList<RaceObstacle> obstacles, Func<int, float> obstacleX)
    {
        for (var i = 0; i < obstacles.Count; i++)
        {
            var obstacle = obstacles[i];
            var screenY = MathF.Floor(TrackConfig.ScreenHeight + distance - obstacle.WorldY - obstacle.Size.Height);
            if (screenY >= TrackConfig.ScreenHeight || screenY + obstacle.Size.Height <= 0)
                continue;

            var x = obstacleX(i);
            if (obstacle.IsGone(x))
                continue;

            var screenX = offsetX + Math.Floor(x - obstacle.Size.Width / 2.0);
            var bounds = new Rect(screenX, screenY, obstacle.Size.Width, obstacle.Size.Height);
            var bitmap = _bitmaps[obstacle.Kind];
            if (obstacle.Placement.EndX < obstacle.Placement.StartX)
            {
                // идёт справа налево — отражаем картинку
                using (context.PushTransform(Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(bounds.X + bounds.Right, 0)))
                    context.DrawImage(bitmap, bounds);
            }
            else
            {
                context.DrawImage(bitmap, bounds);
            }
        }
    }
}

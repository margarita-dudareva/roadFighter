using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RoadFighter.Client.Game;

internal sealed class ObstacleRenderer
{
    private readonly Bitmap[] _bitmaps;

    public ObstacleRenderer(TrackConfig config)
    {
        var definitions = ObstacleCatalog.ForTrack(config);
        _bitmaps = new Bitmap[definitions.Count];
        var sprites = new ObstacleSpriteInfo[definitions.Count];

        for (var i = 0; i < definitions.Count; i++)
        {
            var definition = definitions[i];
            var uri = new Uri($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/obstacles/{definition.Texture}");
            var bitmap = TrackSpriteLoader.Load(uri, definition.Height);
            _bitmaps[i] = bitmap;
            sprites[i] = new ObstacleSpriteInfo(bitmap.PixelSize.Width, bitmap.PixelSize.Height, definition);
        }
        Sprites = sprites;
    }

    public IReadOnlyList<ObstacleSpriteInfo> Sprites { get; }

    public void Draw(DrawingContext context, int offsetX, PlayerRace player)
    {
        for (var i = 0; i < player.Obstacles.Count; i++)
        {
            var obstacle = player.Obstacles[i];
            var screenY = MathF.Floor(TrackConfig.ScreenHeight + player.Distance - obstacle.WorldY - obstacle.Info.Height);
            if (screenY >= TrackConfig.ScreenHeight || screenY + obstacle.Info.Height <= 0)
                continue;

            var obstacleX = player.GetObstacleX(i);
            if (obstacleX == obstacle.Placement.EndX)
                continue;

            var screenX = offsetX + Math.Floor(obstacleX - obstacle.Info.Width / 2.0);
            var bounds = new Rect(screenX, screenY, obstacle.Info.Width, obstacle.Info.Height);
            var bitmap = _bitmaps[obstacle.Sprite];
            if (obstacle.Placement.EndX < obstacle.Placement.StartX)
            {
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

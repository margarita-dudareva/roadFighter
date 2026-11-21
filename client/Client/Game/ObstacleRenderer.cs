using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RoadFighter.Client.Game;

internal sealed class ObstacleRenderer
{
    private readonly Bitmap[] _bitmaps;

    public ObstacleRenderer(TrackConfig config)
    {
        var definitions = ObstacleCatalog.ForTheme(config.Theme);
        _bitmaps = new Bitmap[definitions.Count];
        var sprites = new ObstacleSpriteInfo[definitions.Count];

        for (var i = 0; i < definitions.Count; i++)
        {
            var definition = definitions[i];
            var uri = new Uri($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/obstacles/{definition.Texture}");
            var bitmap = TrackSpriteLoader.Load(uri, definition.Height);
            _bitmaps[i] = bitmap;
            sprites[i] = new ObstacleSpriteInfo(bitmap.PixelSize.Width, bitmap.PixelSize.Height, definition.Effect);
        }
        Sprites = sprites;
    }

    public IReadOnlyList<ObstacleSpriteInfo> Sprites { get; }

    public void Draw(DrawingContext context, int offsetX, float distance, IReadOnlyList<RaceObstacle> obstacles)
    {
        foreach (var obstacle in obstacles)
        {
            var screenY = MathF.Floor(TrackConfig.ScreenHeight + distance - obstacle.WorldY - obstacle.Info.Height);
            if (screenY >= TrackConfig.ScreenHeight || screenY + obstacle.Info.Height <= 0)
                continue;

            var screenX = offsetX + Math.Floor(obstacle.CenterX - obstacle.Info.Width / 2.0);
            context.DrawImage(_bitmaps[obstacle.Sprite], new Rect(screenX, screenY, obstacle.Info.Width, obstacle.Info.Height));
        }
    }
}

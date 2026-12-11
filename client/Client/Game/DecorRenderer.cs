using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RoadFighter.Client.Game;

/// <summary>
/// Загружает спрайты декора и рисует декор видимых кусков. Расстановку берёт у DecorSpawner.
/// Спрайты грузятся один раз (через SpriteLoader), а расстановка пересоздаётся на каждый заезд — у заездов разный seed.
/// </summary>
public sealed class DecorRenderer
{
    private const int MovingBackgroundGap = 240;
    private readonly Bitmap[] _bitmaps;
    private readonly DecorSpriteInfo[] _infos;
    private readonly Bitmap? _movingBackgroundBitmap;
    private readonly (int X, float Speed) _movingBackground;
    public DecorSpawner Spawner { get; private set; }

    public DecorRenderer(TrackConfig config)
    {
        if (config.Appearance.MovingBackground is { } background)
        {
            _movingBackgroundBitmap = SpriteLoader.LoadCropped(
                $"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/{background.File}", background.Height);
            _movingBackground = (background.X, background.Speed);
        }

        var names = config.Appearance.DecorTextures;
        _bitmaps = new Bitmap[names.Length];
        _infos = new DecorSpriteInfo[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            var (file, kind, height) = names[i];
            _bitmaps[i] = SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/{file}", height);
            _infos[i] = new DecorSpriteInfo(kind, _bitmaps[i].PixelSize.Width, _bitmaps[i].PixelSize.Height);
        }
        Spawner = new DecorSpawner(config, _infos);
    }

    /// <summary>Новый заезд: та же тема (спрайты), но своя расстановка по seed из config.</summary>
    public void Reset(TrackConfig config) => Spawner = new DecorSpawner(config, _infos);

    /// <summary>Рисует декор половины экрана. Объект куска first-1 тоже может заходить на экран своей верхней частью.</summary>
    public void Draw(DrawingContext context, int offsetX, float distance, float time)
    {
        DrawMovingBackground(context, offsetX, distance, time);

        var first = (int)Math.Floor(distance / TrackConfig.PieceHeight);
        var items = new List<DecorItem>();
        for (var piece = first - 1; piece <= first + 2; piece++)
            items.AddRange(Spawner.GetPiece(piece));

        // сначала те, что дальше (выше по трассе) — нижние закрывают верхние
        foreach (var item in items.OrderByDescending(i => i.WorldY))
        {
            var screenY = (int)Math.Floor(TrackConfig.ScreenHeight - (item.WorldY - distance) - item.Height);
            if (screenY >= TrackConfig.ScreenHeight || screenY + item.Height <= 0)
                continue;
            context.DrawImage(_bitmaps[item.Sprite], new Rect(offsetX + item.X, screenY, item.Width, item.Height));
        }
    }

    private void DrawMovingBackground(DrawingContext context, int offsetX, float distance, float time)
    {
        if (_movingBackgroundBitmap is not { } bitmap)
            return;

        var (x, speed) = _movingBackground;
        var size = bitmap.PixelSize;
        var period = TrackConfig.ScreenHeight + size.Height + MovingBackgroundGap;
        var position = distance - time * speed + TrackConfig.ScreenHeight / 2f;
        // Повторяем вход спрайта за пределами кадра, чтобы переход оставался незаметным.
        var y = MathF.Floor(position - MathF.Floor(position / period) * period) - size.Height;
        if (y < TrackConfig.ScreenHeight)
            context.DrawImage(bitmap, new Rect(offsetX + x, y, size.Width, size.Height));
    }
}

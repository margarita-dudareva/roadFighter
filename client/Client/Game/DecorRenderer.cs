using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RoadFighter.Client.Game;

/// <summary>
/// Загружает спрайты декора и рисует декор видимых кусков. Расстановку берёт у DecorSpawner.
/// Исходные картинки большие и с прозрачными полями: при загрузке обрезаем по видимой части
/// и уменьшаем до высоты из TrackConfig.
/// </summary>
public sealed class DecorRenderer
{
    private const byte AlphaThreshold = 24;

    private readonly Bitmap[] _bitmaps;
    public DecorSpawner Spawner { get; }

    public DecorRenderer(TrackConfig config)
    {
        var names = config.DecorTextures;
        _bitmaps = new Bitmap[names.Length];
        var infos = new DecorSpriteInfo[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            var kind = KindOf(names[i]);
            _bitmaps[i] = Load(config, names[i], HeightOf(kind));
            infos[i] = new DecorSpriteInfo(kind, _bitmaps[i].PixelSize.Width, _bitmaps[i].PixelSize.Height);
        }
        Spawner = new DecorSpawner(config, infos);
    }

    /// <summary>Рисует декор половины экрана. Объект куска first-1 тоже может заходить на экран своей верхней частью.</summary>
    public void Draw(DrawingContext context, int offsetX, float distance)
    {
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

    private static DecorKind KindOf(string file) =>
        file.StartsWith("house", StringComparison.OrdinalIgnoreCase) ? DecorKind.House
        : file.StartsWith("tree", StringComparison.OrdinalIgnoreCase) ? DecorKind.Tree
        : DecorKind.Bush;

    private static int HeightOf(DecorKind kind) => kind switch
    {
        DecorKind.House => TrackConfig.HouseHeight,
        DecorKind.Tree => TrackConfig.TreeHeight,
        _ => TrackConfig.BushHeight,
    };

    private static Bitmap Load(TrackConfig config, string name, int targetHeight)
    {
        var uri = new Uri($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/{name}");
        var source = new Bitmap(AssetLoader.Open(uri));
        var crop = VisibleBounds(source);

        var scale = (double)targetHeight / crop.Height;
        var target = new PixelSize(Math.Max(1, (int)Math.Round(crop.Width * scale)), targetHeight);

        var result = new RenderTargetBitmap(target);
        using (var context = result.CreateDrawingContext())
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
        {
            context.DrawImage(source, new Rect(crop.X, crop.Y, crop.Width, crop.Height), new Rect(0, 0, target.Width, target.Height));
        }
        return result;
    }

    /// <summary>Границы непрозрачной части картинки (отсекает пустые прозрачные поля).</summary>
    private static PixelRect VisibleBounds(Bitmap bitmap)
    {
        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var buffer = new byte[stride * size.Height];
        unsafe
        {
            fixed (byte* ptr = buffer)
                bitmap.CopyPixels(new PixelRect(size), (IntPtr)ptr, buffer.Length, stride);
        }

        // формат пикселя: BGRA или RGBA — альфа в любом случае четвёртый байт
        int minX = size.Width, minY = size.Height, maxX = -1, maxY = -1;
        for (var y = 0; y < size.Height; y++)
        {
            var row = y * stride;
            for (var x = 0; x < size.Width; x++)
            {
                if (buffer[row + x * 4 + 3] < AlphaThreshold) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                maxY = y;
            }
        }
        return maxX < 0 ? new PixelRect(size) : new PixelRect(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }
}

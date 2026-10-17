using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RoadFighter.Client.Game;

/// <summary>
/// Рисует дорогу из кусков по distance игрока — без списков и удаления объектов.
/// Куски: 0 = start, 1..N-2 = track, N-1 = finish; рисуются три куска, начиная с first.
/// </summary>
public sealed class ScrollingTrack
{
    private readonly TrackConfig _config;
    private readonly Dictionary<string, Bitmap> _textures = new();

    public ScrollingTrack(TrackConfig config)
    {
        _config = config;
        foreach (var name in new[] { config.StartTexture, config.TrackTexture, config.FinishTexture })
            _textures[name] = LoadPiece(name, name == config.FinishTexture);
    }

    /// <summary>Рисует половину экрана: offsetX — 0 или 320, distance — игрока этой половины.</summary>
    public void Draw(DrawingContext context, int offsetX, float distance)
    {
        var first = (int)Math.Floor(distance / TrackConfig.PieceHeight);
        var offset = distance - first * TrackConfig.PieceHeight; // на сколько первый кусок сдвинут вниз

        for (var k = 0; k < 3; k++)
        {
            var piece = first + k;
            if (piece < 0)
                continue;

            // целое число пикселей — иначе на стыках кусков появляются швы
            var y = (int)Math.Floor(offset) - k * TrackConfig.PieceHeight;
            // за финишем (piece >= N) продолжаем рисовать дорогу, чтобы над финишем не было пустоты
            var bitmap = _textures[piece >= _config.TrackPieces ? _config.TrackTexture : _config.TextureFor(piece)];
            context.DrawImage(bitmap, new Rect(offsetX, y, TrackConfig.PieceWidth, TrackConfig.PieceHeight));
        }
    }

    /// <summary>
    /// Загружает кусок и приводит к 320×360 один раз (с качественным сглаживанием), чтобы потом
    /// растягивать готовый кадр nearest-neighbor. Если файл другого размера — пишет предупреждение.
    /// </summary>
    private Bitmap LoadPiece(string name, bool alignToStartRoad)
    {
        var uri = new Uri($"avares://RoadFighter.Client/Assets/Road/{_config.Theme}/track/{name}");
        var source = new Bitmap(AssetLoader.Open(uri));
        var target = new PixelSize(TrackConfig.PieceWidth, TrackConfig.PieceHeight);
        if (alignToStartRoad)
            return AlignFinish(source, target);
        if (source.PixelSize == target)
            return source;

        Console.Error.WriteLine(
            $"[Track] {name}: {source.PixelSize.Width}x{source.PixelSize.Height}, ожидалось {target.Width}x{target.Height} — масштабирую при загрузке.");
        return source.CreateScaledBitmap(target, BitmapInterpolationMode.HighQuality);
    }

    /// <summary>
    /// В finish.png дорога уже и левее, чем в start/track, из-за этого на стыке виден излом.
    /// Масштабируем картинку (одинаково по обеим осям) так, чтобы ширина дороги совпала,
    /// сдвигаем дорогу на место и привязываем низ куска к низу — лишнее сверху обрезается.
    /// </summary>
    private static Bitmap AlignFinish(Bitmap source, PixelSize target)
    {
        var scale = (TrackConfig.StartRoadRightSrc - TrackConfig.StartRoadLeftSrc)
                    / (TrackConfig.FinishRoadRightSrc - TrackConfig.FinishRoadLeftSrc);
        var srcW = (float)source.PixelSize.Width;
        var srcH = (float)source.PixelSize.Height;

        // прямоугольник, куда ляжет вся картинка, в пикселях исходника
        var dx = TrackConfig.StartRoadLeftSrc - TrackConfig.FinishRoadLeftSrc * scale;
        var dy = srcH - srcH * scale;
        var k = target.Width / srcW; // исходник → 320×360 (пропорции у файлов одинаковые)
        var ky = target.Height / srcH;
        var dest = new Rect(dx * k, dy * ky, srcW * scale * k, srcH * scale * ky);

        var result = new RenderTargetBitmap(target);
        using (var context = result.CreateDrawingContext())
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
        {
            context.DrawImage(source, new Rect(0, 0, srcW, srcH), dest);
        }
        return result;
    }
}

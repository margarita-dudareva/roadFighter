using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RoadFighter.Client.Game;

/// <summary>
/// Загрузка игровых спрайтов. Исходные картинки большие и с прозрачными полями: обрезаем по видимой части
/// и уменьшаем до нужной высоты на экране (один раз, с качественным сглаживанием).
/// </summary>
public static class SpriteLoader
{
    private const byte AlphaThreshold = 24;

    /// <summary>Обрезает прозрачные поля для размещения спрайта в интерфейсе.</summary>
    public static CroppedBitmap CropToVisibleBounds(Bitmap bitmap) =>
        new() { Source = bitmap, SourceRect = VisibleBounds(bitmap) };

    /// <param name="uri">avares://… путь к картинке.</param>
    /// <param name="targetHeight">Высота результата в пикселях виртуального экрана.</param>
    /// <param name="rotate180">Развернуть картинку (машина, нарисованная носом вниз, поедет вверх).</param>
    public static Bitmap LoadCropped(string uri, int targetHeight, bool rotate180 = false) =>
        Load(uri, crop => new PixelSize(Math.Max(1, (int)Math.Round(crop.Width * ((double)targetHeight / crop.Height))), targetHeight), rotate180);

    /// <summary>
    /// То же, но ровно в заданном размере — размеры машин и препятствий задаёт <see cref="RoadFighter.Shared.Game.TrackLayout"/>,
    /// по ним же сервер считает столкновения. Если пропорции картинки заметно другие — пишет предупреждение.
    /// </summary>
    public static Bitmap LoadCropped(string uri, RoadFighter.Shared.Game.SpriteSize size, bool rotate180 = false) =>
        Load(uri, crop =>
        {
            var expectedWidth = crop.Width * ((double)size.Height / crop.Height);
            if (Math.Abs(expectedWidth - size.Width) > 1.5)
                Console.Error.WriteLine($"[Sprite] {uri}: по картинке ширина {expectedWidth:F1}, в TrackLayout {size.Width} — обновите TrackLayout.");
            return new PixelSize(size.Width, size.Height);
        }, rotate180);

    /// <summary>
    /// Без обрезки — картинка целиком в заданном размере. Для кадров анимации: у кадров одинаковое поле,
    /// а видимая часть разная (облачко растёт), обрезка заставила бы эффект прыгать.
    /// </summary>
    public static Bitmap LoadScaled(string uri, PixelSize size) => Load(uri, _ => size, rotate180: false, crop: false);

    private static Bitmap Load(string uri, Func<PixelRect, PixelSize> targetSize, bool rotate180, bool crop = true)
    {
        using var stream = AssetLoader.Open(new Uri(uri));
        using var source = new Bitmap(stream);
        var bounds = crop ? VisibleBounds(source) : new PixelRect(source.PixelSize);
        return Draw(source, bounds, targetSize(bounds), rotate180);
    }

    private static Bitmap Draw(Bitmap source, PixelRect crop, PixelSize target, bool rotate180)
    {
        var result = new RenderTargetBitmap(target);
        using (var context = result.CreateDrawingContext())
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality }))
        using (context.PushTransform(rotate180
                   ? Matrix.CreateRotation(Math.PI) * Matrix.CreateTranslation(target.Width, target.Height)
                   : Matrix.Identity))
        {
            context.DrawImage(source, new Rect(crop.X, crop.Y, crop.Width, crop.Height), new Rect(0, 0, target.Width, target.Height));
        }
        return result;
    }

    /// <summary>Копия картинки, развёрнутая на 180° (та же машина, но едет в другую сторону).</summary>
    public static Bitmap Rotate180(Bitmap source)
    {
        var size = source.PixelSize;
        var result = new RenderTargetBitmap(size);
        using (var context = result.CreateDrawingContext())
        using (context.PushTransform(Matrix.CreateRotation(Math.PI) * Matrix.CreateTranslation(size.Width, size.Height)))
        {
            context.DrawImage(source, new Rect(0, 0, size.Width, size.Height));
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

using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RoadFighter.Client.Game;

/// <summary>
/// Загружает спрайты декора и рисует декор видимых кусков. Расстановку берёт у DecorSpawner.
/// Исходные картинки большие и с прозрачными полями: при загрузке обрезаем по видимой части
/// и уменьшаем до высоты из TrackConfig.
/// </summary>
public sealed class DecorRenderer
{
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
            var uri = new Uri($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/objects/{names[i]}");
            _bitmaps[i] = TrackSpriteLoader.Load(uri, HeightOf(kind));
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
}

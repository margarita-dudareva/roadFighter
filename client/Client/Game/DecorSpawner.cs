using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>Размер и тип одного спрайта декора (уже после масштабирования). Без привязки к графике.</summary>
public readonly record struct DecorSpriteInfo(DecorKind Kind, int Width, int Height);

/// <summary>Один объект декора. WorldY — мировая координата НИЗА объекта (растёт вверх по трассе).</summary>
public readonly record struct DecorItem(int Sprite, int X, int WorldY, int Width, int Height);

/// <summary>
/// Детерминированная расстановка декора: результат зависит только от seed трассы и номера куска,
/// поэтому у обоих игроков и при каждом запуске она одинаковая. Без отрисовки — позже переедет на сервер.
/// </summary>
public sealed class DecorSpawner
{
    private const int PlacementAttempts = 15;
    private readonly TrackConfig _config;
    private readonly DecorSpriteInfo[] _sprites;
    private readonly Dictionary<int, DecorItem[]> _cache = new();

    public DecorSpawner(TrackConfig config, DecorSpriteInfo[] sprites)
    {
        _config = config;
        _sprites = sprites;
    }

    /// <summary>Декор куска (кэшируется). У start, finish и кусков за финишем декора нет.</summary>
    public DecorItem[] GetPiece(int piece)
    {
        const int chaseDecorPieces = 24;
        if (_config.Layout.HasWolfChase && piece > chaseDecorPieces)
        {
            var repeatedPiece = 1 + (piece - 1) % chaseDecorPieces;
            var shift = (piece - repeatedPiece) * TrackConfig.PieceHeight;
            return GetPiece(repeatedPiece).Select(item => item with { WorldY = item.WorldY + shift }).ToArray();
        }

        if (piece <= 0 || (!_config.Layout.HasWolfChase && piece >= _config.TrackPieces - 1) || _sprites.Length == 0)
            return Array.Empty<DecorItem>();
        if (_cache.TryGetValue(piece, out var cached))
            return cached;

        var items = Generate(piece);
        _cache[piece] = items;
        return items;
    }

    private DecorItem[] Generate(int piece)
    {
        // Не HashCode.Combine: он случайный для каждого запуска процесса
        var rng = new Random(unchecked(_config.Seed * 73856093 ^ piece * 19349663));
        var appearance = _config.Appearance;
        var placed = new List<DecorItem>();
        // на кусок и сторону — не больше одного дома
        var houseOnSide = new bool[2];
        var count = rng.Next(appearance.DecorMinPerPiece, appearance.DecorMaxPerPiece + 1);

        // для проверки наложений учитываем и объекты предыдущего куска (они заходят на границу)
        var neighbours = piece - 1 > 0 ? GetPiece(piece - 1) : Array.Empty<DecorItem>();

        for (var n = 0; n < count; n++)
        {
            var side = appearance.DecorRightOnly ? 1 : rng.Next(2); // 0 — слева, 1 — справа
            var sprite = rng.Next(_sprites.Length);
            if (_sprites[sprite].Kind == DecorKind.House && houseOnSide[side])
            {
                sprite = PickNonHouse(rng);
                if (sprite < 0) continue;
            }

            var info = _sprites[sprite];
            var minX = side == 0 ? -info.Width / 2 : appearance.DecorRightMinX;
            var maxX = side == 0 ? appearance.DecorLeftMaxX - info.Width : TrackConfig.HalfWidth - info.Width / 2;
            if (minX > maxX)
                continue;

            for (var attempt = 0; attempt < PlacementAttempts; attempt++)
            {
                var x = rng.Next(minX, maxX + 1);
                var worldY = piece * TrackConfig.PieceHeight + rng.Next(TrackConfig.PieceHeight);
                var item = new DecorItem(sprite, x, worldY, info.Width, info.Height);

                if (Overlaps(item, placed) || Overlaps(item, neighbours))
                    continue;

                placed.Add(item);
                if (info.Kind == DecorKind.House) houseOnSide[side] = true;
                break;
            }
        }
        return placed.ToArray();
    }

    private int PickNonHouse(Random rng)
    {
        var candidates = Enumerable.Range(0, _sprites.Length).Where(i => _sprites[i].Kind != DecorKind.House).ToArray();
        return candidates.Length == 0 ? -1 : candidates[rng.Next(candidates.Length)];
    }

    private static bool Overlaps(DecorItem a, IEnumerable<DecorItem> others)
    {
        foreach (var b in others)
        {
            if (a.X < b.X + b.Width && b.X < a.X + a.Width &&
                a.WorldY < b.WorldY + b.Height && b.WorldY < a.WorldY + a.Height)
                return true;
        }
        return false;
    }
}

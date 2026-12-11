namespace RoadFighter.Shared.Game;

/// <summary>Лужа грязи на асфальте. X — левый край, WorldY — мировая координата НИЗА.</summary>
public readonly record struct MudPatch(int Id, int X, int WorldY, int Width, int Height);

/// <summary>
/// Детерминированная расстановка грязи: не больше одной лужи на кусок, место зависит только от seed и номера куска.
/// Лужи стоят на месте.
/// </summary>
public sealed class MudSpawner
{
    private readonly TrackLayout _layout;
    private readonly int _seed;
    private readonly Dictionary<int, MudPatch?> _cache = new();

    public MudSpawner(TrackLayout layout, int seed)
    {
        _layout = layout;
        _seed = seed;
    }

    /// <summary>Лужи, хотя бы частично попадающие в полосу мира [fromY, toY].</summary>
    public void Collect(List<MudPatch> result, float fromY, float toY)
    {
        result.Clear();
        if (_layout.MudSprite is not { } size)
            return;

        var first = Math.Max(RaceRules.FirstMudPiece, (int)Math.Floor((fromY - size.Height) / RaceRules.PieceHeight));
        var last = Math.Min(_layout.TrackPieces - 2, (int)Math.Floor(toY / RaceRules.PieceHeight));
        for (var piece = first; piece <= last; piece++)
        {
            if (GetPiece(piece, size) is { } mud && mud.WorldY + mud.Height >= fromY && mud.WorldY <= toY)
                result.Add(mud);
        }
    }

    private MudPatch? GetPiece(int piece, SpriteSize size)
    {
        if (_cache.TryGetValue(piece, out var cached))
            return cached;

        // своя «соль», чтобы расстановка не повторяла поток машин и декор того же куска
        var rng = new Random(unchecked(_seed * 73856093 ^ piece * 19349663 ^ 0x5BD1E995));
        var (width, height) = size;
        MudPatch? mud = null;
        if (rng.NextDouble() < RaceRules.MudChance)
        {
            var x = rng.Next(_layout.RoadLeft + 2, _layout.RoadRight - width - 2 + 1);
            var y = piece * RaceRules.PieceHeight + rng.Next(RaceRules.PieceHeight - height);
            mud = new MudPatch(piece, x, y, width, height);
        }

        _cache[piece] = mud;
        return mud;
    }
}

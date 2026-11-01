namespace RoadFighter.Client.Game;

/// <summary>Лужа грязи на асфальте. X — левый край, WorldY — мировая координата НИЗА.</summary>
public readonly record struct MudPatch(int Id, int X, int WorldY, int Width, int Height);

/// <summary>
/// Детерминированная расстановка грязи: не больше одной лужи на кусок, место зависит только от seed и номера куска —
/// у обоих игроков одинаково. Лужи стоят на месте. Без отрисовки.
/// </summary>
public sealed class MudSpawner
{
    private readonly TrackConfig _config;
    private readonly int _width;
    private readonly int _height;
    private readonly Dictionary<int, MudPatch?> _cache = new();

    public MudSpawner(TrackConfig config, int width, int height)
    {
        _config = config;
        _width = width;
        _height = height;
    }

    /// <summary>Лужи, хотя бы частично попадающие в полосу мира [fromY, toY].</summary>
    public void Collect(List<MudPatch> result, float fromY, float toY)
    {
        result.Clear();
        var first = Math.Max(TrackConfig.FirstMudPiece, (int)Math.Floor((fromY - _height) / TrackConfig.PieceHeight));
        var last = Math.Min(_config.TrackPieces - 2, (int)Math.Floor(toY / TrackConfig.PieceHeight));
        for (var piece = first; piece <= last; piece++)
        {
            if (GetPiece(piece) is { } mud && mud.WorldY + mud.Height >= fromY && mud.WorldY <= toY)
                result.Add(mud);
        }
    }

    private MudPatch? GetPiece(int piece)
    {
        if (_cache.TryGetValue(piece, out var cached))
            return cached;

        // своя «соль», чтобы расстановка не повторяла поток машин и декор того же куска
        var rng = new Random(unchecked(_config.Seed * 73856093 ^ piece * 19349663 ^ 0x5BD1E995));
        MudPatch? mud = null;
        if (rng.NextDouble() < TrackConfig.MudChance)
        {
            var x = rng.Next(TrackConfig.AsphaltLeft + 2, TrackConfig.AsphaltRight - _width - 2 + 1);
            var y = piece * TrackConfig.PieceHeight + rng.Next(TrackConfig.PieceHeight - _height);
            mud = new MudPatch(piece, x, y, _width, _height);
        }

        _cache[piece] = mud;
        return mud;
    }
}

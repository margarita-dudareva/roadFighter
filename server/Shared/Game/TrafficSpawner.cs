namespace RoadFighter.Shared.Game;

/// <summary>Машина потока в момент времени. X — центр, WorldY — мировая координата НИЗА (растёт вверх по трассе).</summary>
public readonly record struct TrafficCar(int Id, int Sprite, float X, float WorldY, int Width, int Height, float Speed)
{
    public bool Oncoming => Speed < 0;
}

/// <summary>
/// Детерминированный поток машин. Каждая машина рождается в своём куске трассы — где именно, зависит только
/// от seed, полосы и номера куска, — и дальше едет с постоянной скоростью полосы: worldY(t) = startY + speed·t,
/// t — время от старта заезда. Сервер и клиенты с одним seed видят машины в одних и тех же местах.
/// </summary>
public sealed class TrafficSpawner
{
    private readonly record struct Spawn(int Id, int Sprite, int StartY);

    private readonly TrackLayout _layout;
    private readonly int _seed;
    private readonly int _maxHeight;
    private readonly Dictionary<(int Lane, int Piece), Spawn[]> _cache = new();

    public TrafficSpawner(TrackLayout layout, int seed)
    {
        _layout = layout;
        _seed = seed;
        _maxHeight = layout.TrafficSprites.Count == 0 ? 0 : layout.TrafficSprites.Max(s => s.Height);
    }

    /// <summary>Машины, которые в момент <paramref name="time"/> хотя бы частично попадают в полосу мира [fromY, toY].</summary>
    public void Collect(List<TrafficCar> result, float fromY, float toY, float time)
    {
        result.Clear();
        var sprites = _layout.TrafficSprites;
        if (sprites.Count == 0)
            return;

        for (var lane = 0; lane < _layout.Lanes.Count; lane++)
        {
            var info = _layout.Lanes[lane];
            var shift = info.Speed * time;
            // машина попадает в [fromY, toY], если её низ в [fromY - высота, toY]; в момент старта он был на shift ниже
            var firstPiece = Math.Max(info.FirstPiece, (int)Math.Floor((fromY - _maxHeight - shift) / RaceRules.PieceHeight));
            var lastPiece = (int)Math.Floor((toY - shift) / RaceRules.PieceHeight);
            if (info.Speed > 0)
                lastPiece = Math.Min(lastPiece, _layout.TrackPieces - 2); // на финишном куске попутных на старте нет

            for (var piece = firstPiece; piece <= lastPiece; piece++)
            {
                foreach (var spawn in GetPiece(lane, piece))
                {
                    var sprite = sprites[spawn.Sprite];
                    var y = spawn.StartY + shift;
                    if (y + sprite.Height < fromY || y > toY)
                        continue;
                    result.Add(new TrafficCar(spawn.Id, spawn.Sprite, info.X, y, sprite.Width, sprite.Height, info.Speed));
                }
            }
        }
    }

    /// <summary>
    /// Машины полосы, родившиеся в куске (кэшируется). Кусок делится на слоты по высоте, в слоте — не больше одной
    /// машины и с отступами от краёв, поэтому машины одной полосы не перекрываются.
    /// </summary>
    private Spawn[] GetPiece(int lane, int piece)
    {
        if (_cache.TryGetValue((lane, piece), out var cached))
            return cached;

        // Не HashCode.Combine: он случайный для каждого запуска процесса, а нам нужно одинаково у всех
        var rng = new Random(unchecked(_seed * 73856093 ^ piece * 19349663 ^ (lane + 1) * 83492791));
        const int slotHeight = RaceRules.PieceHeight / RaceRules.TrafficSlotsPerPiece;
        var sprites = _layout.TrafficSprites;
        var spawns = new List<Spawn>(RaceRules.TrafficSlotsPerPiece);
        for (var slot = 0; slot < RaceRules.TrafficSlotsPerPiece; slot++)
        {
            if (rng.NextDouble() >= _layout.Lanes[lane].Chance)
                continue;

            var sprite = rng.Next(sprites.Count);
            var free = Math.Max(0, slotHeight - 2 * RaceRules.TrafficSlotMargin - sprites[sprite].Height);
            var y = piece * RaceRules.PieceHeight + slot * slotHeight + RaceRules.TrafficSlotMargin + rng.Next(free + 1);
            var id = (piece * _layout.Lanes.Count + lane) * RaceRules.TrafficSlotsPerPiece + slot;
            spawns.Add(new Spawn(id, sprite, y));
        }

        var result = spawns.ToArray();
        _cache[(lane, piece)] = result;
        return result;
    }
}

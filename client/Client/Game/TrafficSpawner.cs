namespace RoadFighter.Client.Game;

/// <summary>Размер спрайта машины потока на экране (уже после масштабирования). Без привязки к графике.</summary>
public readonly record struct TrafficSpriteInfo(int Width, int Height);

/// <summary>Полоса потока: X центра машин, скорость (px/с; отрицательная — едут вниз, навстречу игроку),
/// вероятность машины в слоте и первый кусок, где машины появляются.</summary>
public readonly record struct TrafficLane(int X, float Speed, double Chance, int FirstPiece);

/// <summary>Машина потока в момент времени. X — центр, WorldY — мировая координата НИЗА (растёт вверх по трассе).</summary>
public readonly record struct TrafficCar(int Id, int Sprite, float X, float WorldY, int Width, int Height, float Speed)
{
    public bool Oncoming => Speed < 0;
}

/// <summary>
/// Детерминированный поток машин. Каждая машина рождается в своём куске трассы — где именно, зависит только
/// от seed, полосы и номера куска, — и дальше едет с постоянной скоростью полосы: worldY(t) = startY + speed·t,
/// t — время от старта заезда. Поэтому у игроков с одним seed в один и тот же момент машины стоят в одних и тех же
/// местах, и пересылать их по сети не нужно. Без отрисовки — машины отсюда берут и физика, и рендер.
/// </summary>
public sealed class TrafficSpawner
{
    /// <summary>0 — встречная полоса, 1 и 2 — попутные (медленная и быстрая).</summary>
    public static readonly TrafficLane[] Lanes =
    {
        new(TrackConfig.OncomingLaneX, TrackConfig.OncomingLaneSpeed, TrackConfig.OncomingTrafficChance, TrackConfig.FirstOncomingTrafficPiece),
        new(TrackConfig.ForwardLaneLeftX, TrackConfig.SlowLaneSpeed, TrackConfig.ForwardTrafficChance, TrackConfig.FirstForwardTrafficPiece),
        new(TrackConfig.ForwardLaneRightX, TrackConfig.FastLaneSpeed, TrackConfig.ForwardTrafficChance, TrackConfig.FirstForwardTrafficPiece),
    };

    private readonly record struct Spawn(int Id, int Sprite, int StartY);

    private readonly TrackConfig _config;
    private readonly IReadOnlyList<TrafficLane> _lanes;
    private readonly TrafficSpriteInfo[] _sprites;
    private readonly int _maxHeight;
    private readonly Dictionary<(int Lane, int Piece), Spawn[]> _cache = new();

    public TrafficSpawner(TrackConfig config, TrafficSpriteInfo[] sprites)
    {
        _config = config;
        _lanes = config.Lanes ?? Lanes;
        _sprites = sprites;
        _maxHeight = sprites.Length == 0 ? 0 : sprites.Max(s => s.Height);
    }

    /// <summary>Машины, которые в момент <paramref name="time"/> хотя бы частично попадают в полосу мира [fromY, toY].</summary>
    public void Collect(List<TrafficCar> result, float fromY, float toY, float time)
    {
        result.Clear();
        if (_sprites.Length == 0)
            return;

        for (var lane = 0; lane < _lanes.Count; lane++)
        {
            var info = _lanes[lane];
            var shift = info.Speed * time;
            // машина попадает в [fromY, toY], если её низ в [fromY - высота, toY]; в момент старта он был на shift ниже
            var firstPiece = Math.Max(info.FirstPiece, (int)Math.Floor((fromY - _maxHeight - shift) / TrackConfig.PieceHeight));
            var lastPiece = (int)Math.Floor((toY - shift) / TrackConfig.PieceHeight);
            if (info.Speed > 0)
                lastPiece = Math.Min(lastPiece, _config.TrackPieces - 2); // на финишном куске попутных на старте нет

            for (var piece = firstPiece; piece <= lastPiece; piece++)
            {
                foreach (var spawn in GetPiece(lane, piece))
                {
                    var sprite = _sprites[spawn.Sprite];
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

        // Не HashCode.Combine: он случайный для каждого запуска процесса, а нам нужно одинаково у всех клиентов
        var rng = new Random(unchecked(_config.Seed * 73856093 ^ piece * 19349663 ^ (lane + 1) * 83492791));
        const int slotHeight = TrackConfig.PieceHeight / TrackConfig.TrafficSlotsPerPiece;
        var spawns = new List<Spawn>(TrackConfig.TrafficSlotsPerPiece);
        for (var slot = 0; slot < TrackConfig.TrafficSlotsPerPiece; slot++)
        {
            if (rng.NextDouble() >= _lanes[lane].Chance)
                continue;

            var sprite = rng.Next(_sprites.Length);
            var free = Math.Max(0, slotHeight - 2 * TrackConfig.TrafficSlotMargin - _sprites[sprite].Height);
            var y = piece * TrackConfig.PieceHeight + slot * slotHeight + TrackConfig.TrafficSlotMargin + rng.Next(free + 1);
            var id = (piece * _lanes.Count + lane) * TrackConfig.TrafficSlotsPerPiece + slot;
            spawns.Add(new Spawn(id, sprite, y));
        }

        var result = spawns.ToArray();
        _cache[(lane, piece)] = result;
        return result;
    }
}

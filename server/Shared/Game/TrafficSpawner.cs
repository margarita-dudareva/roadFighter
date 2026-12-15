namespace RoadFighter.Shared.Game;

/// <summary>
/// Машина потока в момент времени. X — центр, WorldY — мировая координата НИЗА (растёт вверх по трассе).
/// <paramref name="Turn"/> — куда машина сейчас перестраивается (-1 влево, +1 вправо, 0 — едет прямо); для поворота спрайта.
/// </summary>
public readonly record struct TrafficCar(int Id, int Sprite, float X, float WorldY, int Width, int Height, float Speed, float Turn = 0)
{
    public bool Oncoming => Speed < 0;
}

/// <summary>
/// Детерминированный поток машин. Каждая машина рождается в своём куске трассы — где именно, зависит только
/// от seed, полосы и номера куска, — и дальше едет с постоянной скоростью полосы: worldY(t) = startY + speed·t,
/// t — время от старта заезда. Сервер и клиенты с одним seed видят машины в одних и тех же местах.
/// <para>
/// Перестроение: часть машин медленной попутной полосы в какой-то момент уходит в соседнюю быструю и дальше едет
/// с её скоростью. Кто и когда перестраивается, тоже решает seed; перестроение планируется заранее и только туда,
/// где оно ни с кем не пересечётся, поэтому машины не наезжают друг на друга и не телепортируются.
/// </para>
/// </summary>
public sealed class TrafficSpawner
{
    private readonly record struct Spawn(int Id, int Sprite, int StartY);

    /// <summary>Перестроение машины <paramref name="Id"/> из полосы <paramref name="From"/> в <paramref name="To"/>, начало — в момент <paramref name="Start"/>.</summary>
    private readonly record struct LaneChange(int Id, int Sprite, int From, int To, int StartY, float Start);

    /// <summary>Зазор между машинами, который перестроение обязано оставить, px.</summary>
    private const float LaneChangeGap = 14f;
    /// <summary>Типичная скорость игрока: перестроение назначается незадолго до того, как он догонит машину, — чтобы его было видно.</summary>
    private const float PlayerPace = 290f;
    private const float CheckStep = 0.1f;

    private readonly TrackLayout _layout;
    private readonly int _seed;
    private readonly int _maxHeight;
    private readonly Dictionary<(int Lane, int Piece), Spawn[]> _cache = new();
    private readonly LaneChange[] _laneChanges;
    private readonly HashSet<int> _changedIds;

    public TrafficSpawner(TrackLayout layout, int seed)
    {
        _layout = layout;
        _seed = seed;
        _maxHeight = layout.TrafficSprites.Count == 0 ? 0 : layout.TrafficSprites.Max(s => s.Height);
        _laneChanges = PlanLaneChanges();
        _changedIds = _laneChanges.Select(c => c.Id).ToHashSet();
    }

    /// <summary>Сколько машин за заезд перестраивается (для тестов и журнала).</summary>
    public int LaneChangeCount => _laneChanges.Length;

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
                    if (_changedIds.Contains(spawn.Id))
                        continue; // перестраивающиеся — отдельно ниже
                    var sprite = sprites[spawn.Sprite];
                    var y = spawn.StartY + shift;
                    if (y + sprite.Height < fromY || y > toY)
                        continue;
                    result.Add(new TrafficCar(spawn.Id, spawn.Sprite, info.X, y, sprite.Width, sprite.Height, info.Speed));
                }
            }
        }

        foreach (var change in _laneChanges)
        {
            var sprite = sprites[change.Sprite];
            var (x, y, speed, turn) = Position(change, time);
            if (y + sprite.Height < fromY || y > toY)
                continue;
            result.Add(new TrafficCar(change.Id, change.Sprite, x, y, sprite.Width, sprite.Height, speed, turn));
        }
    }

    /// <summary>
    /// Где перестраивающаяся машина в момент <paramref name="time"/>: до начала — в своей полосе, за
    /// <see cref="RaceRules.LaneChangeDuration"/> плавно сдвигается вбок и разгоняется, дальше едет в новой полосе.
    /// </summary>
    private (float X, float Y, float Speed, float Turn) Position(LaneChange change, float time)
    {
        var from = _layout.Lanes[change.From];
        var to = _layout.Lanes[change.To];
        const float duration = RaceRules.LaneChangeDuration;
        if (time <= change.Start)
            return (from.X, change.StartY + from.Speed * time, from.Speed, 0);

        var startY = change.StartY + from.Speed * change.Start;
        var tau = time - change.Start;
        if (tau >= duration)
            return (to.X, startY + (from.Speed + to.Speed) / 2 * duration + to.Speed * (tau - duration), to.Speed, 0);

        var s = tau / duration;
        var k = s * s * (3 - 2 * s); // плавный старт и плавное окончание сдвига
        var y = startY + from.Speed * tau + (to.Speed - from.Speed) * tau * tau / (2 * duration);
        return (from.X + (to.X - from.X) * k, y, from.Speed + (to.Speed - from.Speed) * s, Math.Sign(to.X - from.X) * 4 * s * (1 - s));
    }

    /// <summary>Нижний край машины в момент <paramref name="time"/>: обычной или перестраивающейся.</summary>
    private float BottomAt(int lane, Spawn spawn, float time) =>
        spawn.StartY + _layout.Lanes[lane].Speed * time;

    /// <summary>
    /// Заранее выбирает перестроения для пар «медленная попутная полоса → соседняя быстрая попутная». Кандидат
    /// принимается, только если за всё время манёвра (и с уже принятыми перестроениями — пока оба не закончат) ни с кем
    /// в обеих полосах не сближается ближе <see cref="LaneChangeGap"/>.
    /// </summary>
    private LaneChange[] PlanLaneChanges()
    {
        var lanes = _layout.Lanes;
        if (_layout.TrafficSprites.Count == 0 || _layout.HasWolfChase)
            return [];

        var accepted = new List<LaneChange>();
        for (var from = 0; from < lanes.Count; from++)
        {
            var slow = lanes[from];
            if (slow.Speed <= 0)
                continue;
            var to = Enumerable.Range(0, lanes.Count)
                .Where(j => lanes[j].Speed > slow.Speed && Math.Abs(lanes[j].X - slow.X) <= 40)
                .OrderBy(j => Math.Abs(lanes[j].X - slow.X))
                .DefaultIfEmpty(-1)
                .First();
            if (to < 0)
                continue;

            var fromCars = AllSpawns(from);
            var toCars = AllSpawns(to);
            foreach (var spawn in fromCars)
            {
                if (spawn.StartY >= (_layout.TrackPieces - 2) * RaceRules.PieceHeight)
                    continue; // у финиша не перестраиваются
                var rng = new Random(unchecked(_seed * 2654435 ^ spawn.Id * 40503 ^ 0x5bd1e995));
                if (rng.NextDouble() >= RaceRules.LaneChangeChance)
                    continue;

                // игрок догоняет машину примерно к meet; перестроение начинается чуть раньше
                var meet = spawn.StartY / (PlayerPace - slow.Speed);
                var start = (float)(meet - 0.6 - rng.NextDouble() * 1.6);
                if (start < 1)
                    continue;

                var candidate = new LaneChange(spawn.Id, spawn.Sprite, from, to, spawn.StartY, start);
                if (IsFree(candidate, fromCars, toCars, accepted))
                    accepted.Add(candidate);
            }
        }

        return accepted.ToArray();
    }

    private bool IsFree(LaneChange candidate, Spawn[] fromCars, Spawn[] toCars, List<LaneChange> accepted)
    {
        var sprites = _layout.TrafficSprites;
        var height = sprites[candidate.Sprite].Height;
        var begin = candidate.Start;
        var end = candidate.Start + RaceRules.LaneChangeDuration + CheckStep;

        bool Overlaps(float y, float otherY, int otherHeight) =>
            y < otherY + otherHeight + LaneChangeGap && otherY < y + height + LaneChangeGap;

        // обычные машины обеих полос — на время манёвра (после него с новой полосой скорость общая и зазор не меняется)
        for (var t = begin; t <= end; t += CheckStep)
        {
            var y = Position(candidate, t).Y;
            foreach (var other in fromCars)
                if (other.Id != candidate.Id && Overlaps(y, BottomAt(candidate.From, other, t), sprites[other.Sprite].Height))
                    return false;
            foreach (var other in toCars)
                if (Overlaps(y, BottomAt(candidate.To, other, t), sprites[other.Sprite].Height))
                    return false;
        }

        // уже принятые перестроения в ту же полосу — пока не закончат оба
        foreach (var other in accepted.Where(c => c.To == candidate.To))
        {
            var from = Math.Min(begin, other.Start);
            var until = Math.Max(end, other.Start + RaceRules.LaneChangeDuration + CheckStep);
            for (var t = from; t <= until; t += CheckStep)
                if (Overlaps(Position(candidate, t).Y, Position(other, t).Y, sprites[other.Sprite].Height))
                    return false;
        }

        return true;
    }

    private Spawn[] AllSpawns(int lane)
    {
        var info = _layout.Lanes[lane];
        var last = info.Speed > 0 ? _layout.TrackPieces - 2 : _layout.TrackPieces - 1;
        return Enumerable.Range(info.FirstPiece, Math.Max(0, last - info.FirstPiece + 1))
            .SelectMany(piece => GetPiece(lane, piece))
            .ToArray();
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

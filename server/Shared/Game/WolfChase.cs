namespace RoadFighter.Shared.Game;

public readonly record struct WolfChaseState(float X, float Distance, float FrontDistance, int Hits, bool Caught = false);

/// <summary>
/// Таран волка: <see cref="Aiming"/> — волк выбирает полосу задней машины и встаёт на неё (игроку пора уходить),
/// <see cref="Charging"/> — рывок вперёд по выбранной полосе, <see cref="Recoil"/> — волк отстаёт и не рулит.
/// </summary>
public enum WolfRamPhase : byte { None, Aiming, Charging, Recoil }

/// <summary>Бесконечная дорога: местоположение препятствия определяется его номером и seed заезда.</summary>
public sealed class WolfChaseCourse(TrackLayout layout, int seed)
{
    private const int Spacing = 170;
    private const int FirstObstacle = 490;
    internal const float FollowingDistance = 60;
    public const float MaxTeamGap = 145;
    public static SpriteSize WolfSize { get; } = new(21, 52);
    public WolfChaseState InitialState => new(layout.PlayerStartX, -FollowingDistance, 0, 0);

    public RaceObstacle GetObstacle(int index)
    {
        var random = new Random(unchecked(seed * 73856093 ^ index * 19349663));
        var kind = random.Next(layout.Obstacles.Count);
        var definition = layout.Obstacles[kind];
        var placement = definition.Placements[random.Next(definition.Placements.Count)];
        return new RaceObstacle(kind, FirstObstacle + index * Spacing + random.Next(35),
            definition.Size, placement, definition.CrossingSpeed);
    }

    public const float FirstRamTime = 10f;
    public const float RamAimSeconds = 1.2f;
    public const float RamChargeSeconds = 0.8f;
    public const float RamRecoilSeconds = 0.8f;
    private const float RamInterval = 9f;
    private const float RamJitter = 3f;

    /// <summary>
    /// Фаза тарана в момент <paramref name="time"/> (секунды от старта). Расписание задано seed, поэтому клиент
    /// знает его без сети и заранее показывает предупреждение. Тараны не накладываются: интервал 9 с больше,
    /// чем разброс старта (3 с) плюс длительность тарана (2,8 с).
    /// </summary>
    public WolfRamPhase RamPhaseAt(float time)
    {
        if (time < FirstRamTime)
            return WolfRamPhase.None;

        var last = (int)((time - FirstRamTime) / RamInterval);
        for (var index = last; index >= Math.Max(0, last - 1); index--)
        {
            var elapsed = time - RamStart(index);
            if (elapsed < 0)
                continue;
            if (elapsed < RamAimSeconds)
                return WolfRamPhase.Aiming;
            if (elapsed < RamAimSeconds + RamChargeSeconds)
                return WolfRamPhase.Charging;
            if (elapsed < RamAimSeconds + RamChargeSeconds + RamRecoilSeconds)
                return WolfRamPhase.Recoil;
        }
        return WolfRamPhase.None;
    }

    private float RamStart(int index) =>
        FirstRamTime + index * RamInterval + (float)new Random(unchecked(seed * 83492791 ^ (index + 1) * 1500450271)).NextDouble() * RamJitter;

    public int FirstIndex(float worldY) => Math.Max(0, (int)MathF.Floor((worldY - FirstObstacle - 35) / Spacing));
    public int LastIndex(float worldY) => (int)MathF.Floor((worldY - FirstObstacle) / Spacing);

    public static float ObstacleX(RaceObstacle obstacle, float frontDistance)
    {
        const float carFront = RaceRules.ScreenHeight - RaceRules.CarScreenY;
        if (obstacle.Placement.EndX is not { } endX)
            return obstacle.Placement.StartX;

        const float referenceSpeed = 300;
        var crossingDistance = Math.Abs(endX - obstacle.Placement.StartX) * referenceSpeed / obstacle.CrossingSpeed;
        var progress = Math.Clamp((frontDistance + carFront + 190 - obstacle.WorldY) / crossingDistance, 0, 1);
        return obstacle.Placement.StartX + (endX - obstacle.Placement.StartX) * progress;
    }
}

/// <summary>
/// Волк в погоне «Сельской местности»: каждый тик догоняет машины, по расписанию из seed таранит заднюю,
/// считает свои столкновения с препятствиями. Пойманная машина заканчивает погоню, 20 столкновений волка — победа игроков.
/// </summary>
internal sealed class WolfChase(TrackLayout layout, int seed)
{
    private const int ReactionTicks = 22;
    private const int HitRecoveryTicks = 12;
    private const float WolfSteerSpeed = 100;
    private const float WolfCatchupSpeed = 440;
    internal const float WolfAcceleration = 180;
    private const float WolfBraking = 420;
    private const float MinimumWolfGap = 24;
    private const float PaceGain = 3;
    private const float RamSteerSpeed = 170;
    private const float RamAcceleration = 650;
    private const float RamRunUp = 12;
    private readonly WolfChaseCourse _course = new(layout, seed);
    private WolfRamPhase _ramPhase;
    private float _ramTargetX;
    private readonly Queue<float> _steering = new();
    private int _lastWolfHit = -1;
    private int _recovery;
    private float _previousFrontDistance;
    private float _wolfSpeed;
    private bool _carsInContact;

    public WolfChaseState State { get; private set; } = new(layout.PlayerStartX, -WolfChaseCourse.FollowingDistance, 0, 0);

    public void Observe(RaceParticipant participant)
    {
        if (!participant.Left)
            State = State with { FrontDistance = Math.Max(State.FrontDistance, participant.Racer.Distance) };
    }

    public static float PaceLimit(float distance, float rearDistance, float rearSpeed)
    {
        var separation = distance - rearDistance;
        if (separation <= 0)
            return float.PositiveInfinity;

        return Math.Max(0, rearSpeed + (WolfChaseCourse.MaxTeamGap - separation) * PaceGain);
    }

    public void ResolveCarContact(IReadOnlyList<RaceParticipant> participants)
    {
        if (participants.Count != 2 || participants[0].Left || participants[1].Left)
            return;

        var first = participants[0].Racer;
        var second = participants[1].Racer;
        var separationX = first.CarX - second.CarX;
        var separationY = first.Distance - second.Distance;
        var overlapX = RaceRules.CarWidth - 2 * RaceRules.HitboxInset - Math.Abs(separationX);
        var overlapY = RaceRules.CarHeight - 2 * RaceRules.HitboxInset - Math.Abs(separationY);
        if (overlapX <= 0 || overlapY <= 0)
        {
            _carsInContact = false;
            return;
        }

        if (_carsInContact || first.BlinkTime > 0 || second.BlinkTime > 0 || first.Finished || second.Finished)
            return;

        _carsInContact = true;
        var side = separationX > 0 ? 1 : -1;
        if (overlapX < overlapY)
        {
            first.HitRacer(side, lateralSeparation: overlapX / 2);
            second.HitRacer(-side, lateralSeparation: overlapX / 2);
        }
        else
        {
            first.HitRacer(side, rearSeparation: separationY <= 0 ? overlapY : 0);
            second.HitRacer(-side, rearSeparation: separationY > 0 ? overlapY : 0);
        }
    }

    public void HitObstacles(Racer racer, float previousX, float previousDistance, ref int lastHit)
    {
        var scan = _course.LastIndex(racer.Distance + RaceRules.ScreenHeight - RaceRules.CarScreenY);
        for (var index = Math.Max(lastHit + 1, _course.FirstIndex(previousDistance)); index <= scan; index++)
        {
            var obstacle = _course.GetObstacle(index);
            var x = WolfChaseCourse.ObstacleX(obstacle, State.FrontDistance);
            if (Intersects(obstacle, previousX, previousDistance, racer.CarX, racer.Distance)
                && racer.TryHitObstacle(obstacle, x, index))
                lastHit = index;
        }
    }

    public RaceInput BotInput(Racer racer)
    {
        var front = racer.Distance + RaceRules.ScreenHeight - RaceRules.CarScreenY;
        var next = _course.GetObstacle(Math.Max(0, _course.LastIndex(front - 20) + 1));
        var obstacleX = WolfChaseCourse.ObstacleX(next, State.FrontDistance);
        var target = obstacleX;
        if (next.WorldY - front < Math.Max(60, racer.Speed * 0.37f) || next.Placement.EndX.HasValue)
        {
            // Если цель близко, уходим на противоположную сторону. Волк реагирует с задержкой.
            target = OtherSide(obstacleX);
        }
        if (_ramPhase is WolfRamPhase.Aiming or WolfRamPhase.Charging && Math.Abs(racer.CarX - _ramTargetX) < 30)
            target = OtherSide(_ramTargetX); // волк идёт на таран по нашей полосе — уходим с неё

        return new RaceInput(true, false, Math.Abs(target - racer.CarX) <= 3 ? 0 : Math.Sign(target - racer.CarX));
    }

    private float OtherSide(float x) =>
        x >= (layout.RoadLeft + layout.RoadRight) / 2f ? layout.Lanes[1].X : layout.Lanes[0].X;

    /// <param name="time">Время заезда в начале тика — по нему идёт расписание таранов.</param>
    public bool Step(Racer? rear, IReadOnlyList<RaceParticipant> participants, float time)
    {
        if (rear is null)
            return false;

        var phase = _course.RamPhaseAt(time);
        if (phase == WolfRamPhase.Aiming && _ramPhase != WolfRamPhase.Aiming)
            _ramTargetX = rear.CarX; // полоса для тарана выбирается один раз — в начале прицеливания
        _ramPhase = phase;

        _steering.Enqueue(rear.CarX);
        var followX = _steering.Count > ReactionTicks ? _steering.Dequeue() : State.X;
        var (targetX, steerSpeed) = phase switch
        {
            WolfRamPhase.Aiming or WolfRamPhase.Charging => (_ramTargetX, RamSteerSpeed),
            WolfRamPhase.Recoil => (State.X, 0f), // после рывка волк отстаёт по прямой, иначе зацепил бы увернувшегося
            _ => (followX, WolfSteerSpeed),
        };
        var stepX = steerSpeed * RaceRules.TickSeconds;
        var x = State.X + Math.Clamp(targetX - State.X, -stepX, stepX);
        var speedLimit = _recovery > 0 ? WolfCatchupSpeed / 2 : WolfCatchupSpeed;
        var idealDistance = phase switch
        {
            WolfRamPhase.Aiming => rear.Distance - WolfChaseCourse.FollowingDistance - RamRunUp, // разбег
            WolfRamPhase.Charging => rear.Distance, // рывок вплотную; ближе MinimumWolfGap не подъедет
            _ => rear.Distance - WolfChaseCourse.FollowingDistance,
        };
        var acceleration = phase == WolfRamPhase.Charging ? RamAcceleration : WolfAcceleration;
        var targetSpeed = Math.Clamp(rear.Speed + (idealDistance - State.Distance) * PaceGain, 0, speedLimit);
        var dt = RaceRules.TickSeconds;
        _wolfSpeed += Math.Clamp(targetSpeed - _wolfSpeed, -WolfBraking * dt, acceleration * dt);
        var distance = Math.Clamp(rear.Distance - MinimumWolfGap, State.Distance, State.Distance + _wolfSpeed * dt);
        _wolfSpeed = (distance - State.Distance) / dt;
        _recovery = Math.Max(0, _recovery - 1);
        foreach (var participant in participants)
        {
            if (!participant.Left && TouchesCar(participant, x, distance))
            {
                State = State with { X = x, Distance = distance, Caught = true };
                return false;
            }
        }

        var hits = State.Hits;
        var scan = _course.LastIndex(distance + RaceRules.ScreenHeight - RaceRules.CarScreenY);
        for (var index = Math.Max(_lastWolfHit + 1, _course.FirstIndex(State.Distance)); index <= scan; index++)
        {
            if (!Intersects(_course.GetObstacle(index), State.X, State.Distance, x, distance, WolfChaseCourse.WolfSize))
                continue;

            hits++;
            _lastWolfHit = index;
            _recovery = HitRecoveryTicks;
            if (hits == layout.WolfHitsToFinish)
                break;
        }

        State = new WolfChaseState(x, distance, State.FrontDistance, hits);
        _previousFrontDistance = State.FrontDistance;
        return hits >= layout.WolfHitsToFinish;
    }

    private bool TouchesCar(RaceParticipant participant, float x, float distance)
    {
        var wolfSize = WolfChaseCourse.WolfSize;
        const float inset = 2 * RaceRules.HitboxInset;
        var halfWidth = (wolfSize.Width + RaceRules.CarWidth) / 2f - inset;
        var racer = participant.Racer;
        float entry = 0, exit = 1;
        return RaceObstacle.IntersectsAxis(participant.PreviousCarX - State.X, racer.CarX - x,
                   -halfWidth, halfWidth, ref entry, ref exit)
            && RaceObstacle.IntersectsAxis(participant.PreviousDistance - State.Distance, racer.Distance - distance,
                -wolfSize.Height + inset, RaceRules.CarHeight - inset, ref entry, ref exit);
    }

    private bool Intersects(RaceObstacle obstacle, float previousX, float previousDistance, float x, float distance,
        SpriteSize? vehicleSize = null)
    {
        var previousObstacleX = WolfChaseCourse.ObstacleX(obstacle, _previousFrontDistance);
        var obstacleX = WolfChaseCourse.ObstacleX(obstacle, State.FrontDistance);
        return !obstacle.IsGone(previousObstacleX)
            && (distance > previousDistance || x != previousX || obstacleX != previousObstacleX)
            && obstacle.IntersectsCar(previousX, previousDistance, x, distance, previousObstacleX, obstacleX, vehicleSize);
    }
}

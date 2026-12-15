namespace RoadFighter.Shared.Game;

/// <summary>
/// Водитель-компьютер. Жмёт газ и прогнозирует на секунду вперёд: где будет он сам (при текущей скорости)
/// и где будут машины потока (они едут с постоянной скоростью своей полосы). Если в его полосе скоро будет
/// машина или препятствие — уходит в полосу, которая дольше всех остаётся свободной (попутные предпочтительнее
/// встречной); если свободной нет и столкновение близко — тормозит. Лужи объезжает, когда есть куда.
/// Решает по тем же данным, что видит игрок, и едет по той же физике.
/// </summary>
public sealed class BotDriver
{
    /// <summary>На сколько секунд вперёд бот прогнозирует обстановку и с каким шагом.</summary>
    private const float Horizon = 1.2f;
    private const float Step = 0.1f;
    /// <summary>Если до столкновения меньше — тормозим, раз увернуться некуда.</summary>
    private const float BrakeThreshold = 0.45f;
    /// <summary>На малой скорости оставляем возможность ехать и рулить, даже если все полосы заняты.</summary>
    private const float ManeuverSpeed = 60f;
    /// <summary>Запас по ширине при объезде, px.</summary>
    private const float Clearance = 3f;

    private readonly List<TrafficCar> _cars = new();
    private readonly List<MudPatch> _mud = new();
    private float? _targetX;

    public RaceInput Decide(Racer racer, float time)
    {
        if (racer.Finished)
            return RaceInput.None;

        var lanes = racer.World.Layout.Lanes;
        var current = _targetX ?? Nearest(lanes, racer.CarX);
        var here = TimeToBlock(racer, racer.CarX, time);
        var brake = false;

        if (here < Horizon || TimeToBlock(racer, current, time) < Horizon)
        {
            // впереди помеха — ищем полосу, свободную дольше всех; при равенстве — попутную и ближнюю
            var best = lanes
                .Select(l => (X: (float)l.X, Free: TimeToBlock(racer, l.X, time), Oncoming: l.Speed < 0))
                .OrderByDescending(l => l.Free)
                .ThenBy(l => l.Oncoming)
                .ThenBy(l => Math.Abs(l.X - racer.CarX))
                .First();
            if (best.Free >= Horizon)
            {
                _targetX = best.X;
            }
            else
            {
                // Свободных полос нет: уходим в попутную и сбрасываем скорость, сохраняя возможность маневрировать.
                var forward = lanes.Where(l => l.Speed > 0)
                    .Select(l => (X: (float)l.X, Free: TimeToBlock(racer, l.X, time)))
                    .OrderByDescending(l => l.Free)
                    .FirstOrDefault();
                _targetX = forward.X > 0 ? forward.X : best.X;
                brake = racer.Speed > ManeuverSpeed
                    && Math.Min(here, forward.X > 0 ? forward.Free : best.Free) < BrakeThreshold;
            }
        }
        else if (lanes.Any(l => l.Speed < 0 && Math.Abs(l.X - current) < 1)
                 && lanes.Where(l => l.Speed > 0).Select(l => (float)l.X).FirstOrDefault(x => TimeToBlock(racer, x, time) >= Horizon) is var free
                 && free > 0)
        {
            // объехали по встречной — при первой возможности возвращаемся в попутную
            _targetX = free;
        }
        else if (Muddy(racer, racer.CarX))
        {
            var clean = lanes.Select(l => (float)l.X)
                .Where(x => !Muddy(racer, x) && TimeToBlock(racer, x, time) >= Horizon)
                .OrderBy(x => Math.Abs(x - racer.CarX))
                .Cast<float?>()
                .FirstOrDefault();
            _targetX = clean ?? _targetX;
        }

        var target = _targetX ?? Nearest(lanes, racer.CarX);
        var diff = target - racer.CarX;
        var steer = Math.Abs(diff) > 2 ? Math.Sign(diff) : 0;
        return new RaceInput(!brake, brake, steer, LowGearFor(racer) && !brake);
    }

    /// <summary>Как опытный игрок: разгоняется на низкой передаче и переключается на высокую у её потолка.</summary>
    public static bool LowGearFor(Racer racer) =>
        racer.Speed < racer.Stats.MaxSpeed * Racer.LowGearMaxSpeedFactor * 0.92f;

    /// <summary>Через сколько секунд машина, оставаясь в полосе <paramref name="x"/>, во что-нибудь упрётся (∞ — ни во что).</summary>
    private float TimeToBlock(Racer racer, float x, float time)
    {
        var bottom = racer.CarBottom;
        var speed = Math.Max(racer.Speed, ManeuverSpeed);
        for (var t = 0f; t <= Horizon; t += Step)
        {
            var from = bottom + speed * t - 2;
            var to = from + RaceRules.CarHeight + 8;
            racer.World.Traffic.Collect(_cars, from, to, time + t);
            foreach (var car in _cars)
            {
                if (Math.Abs(car.X - x) < (car.Width + RaceRules.CarWidth) / 2f + Clearance)
                    return t;
            }

            var obstacles = racer.World.Obstacles;
            for (var i = 0; i < obstacles.Count; i++)
            {
                var obstacle = obstacles[i];
                var obstacleX = racer.ObstacleX(i);
                if (obstacle.IsGone(obstacleX) || obstacle.WorldY + obstacle.Size.Height < from || obstacle.WorldY > to)
                    continue;
                if (Math.Abs(obstacleX - x) < (obstacle.Size.Width + RaceRules.CarWidth) / 2f + Clearance)
                    return t;
            }
        }
        return float.PositiveInfinity;
    }

    private bool Muddy(Racer racer, float x)
    {
        var bottom = racer.CarBottom;
        racer.World.Mud.Collect(_mud, bottom, bottom + RaceRules.CarHeight + racer.Speed * 0.5f);
        return _mud.Any(m => x + RaceRules.CarWidth / 2f > m.X && x - RaceRules.CarWidth / 2f < m.X + m.Width);
    }

    private static float Nearest(IReadOnlyList<TrafficLane> lanes, float x) =>
        lanes.Select(l => (float)l.X).OrderBy(l => Math.Abs(l - x)).First();
}

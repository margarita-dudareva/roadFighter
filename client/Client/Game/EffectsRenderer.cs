using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>
/// Короткие эффекты поверх трассы: следы шин и дым при заносе, искры при ударе, блёстки при подборе монеты,
/// вспышка при поимке болида, конфетти на финише. Только картинка — на игру не влияют.
/// События берутся из того же, что рисуется: флагов машины, счётчика монет, фазы болида (<see cref="IRacerView"/>),
/// поэтому эффекты одинаково работают у своей машины, у соперника и в режиме наблюдателя.
/// Кадры лежат в assets/categories/effects, их рисует скрипт tools/art/make_all.py.
/// </summary>
public sealed class EffectsRenderer
{
    private sealed record Animation(Bitmap[] Frames, double FrameSeconds)
    {
        public double Duration => Frames.Length * FrameSeconds;
    }

    /// <summary>
    /// Эффект на трассе: X — внутри половины экрана, Y — мировая координата центра. У эффекта, который
    /// едет вместе с машиной (<paramref name="FollowsCar"/>), X и Y — смещение от центра машины.
    /// </summary>
    private sealed record Effect(Animation Animation, float X, float Y, double Start, bool FollowsCar);

    /// <summary>Что было у машины в прошлом кадре — по разнице находим события.</summary>
    private sealed class Tracker
    {
        public RacerFlags Flags;
        public int Coins;
        public BolidePhase Bolide;
        public double NextTrail;
        public readonly List<Effect> Under = [];
        public readonly List<Effect> Over = [];
    }

    private const double TrailInterval = 0.12;
    private const int MaxEffectsPerRacer = 40;

    private readonly Animation _skid = Load("skid", 4, 21, 20, 0.3);
    private readonly Animation _smoke = Load("smoke", 5, 12, 12, 0.08);
    private readonly Animation _sparks = Load("sparks", 4, 20, 20, 0.06);
    private readonly Animation _coin = Load("coin_pickup", 5, 14, 14, 0.06);
    private readonly Animation _bolide = Load("bolide_caught", 5, 24, 24, 0.1);
    private readonly Animation _finish = Load("finish", 6, 64, 32, 0.16);

    private readonly Dictionary<IRacerView, Tracker> _trackers = new(ReferenceEqualityComparer.Instance);
    private readonly List<Effect> _world = []; // не привязанные к машине (удары волка)

    /// <summary>Новый заезд — старые эффекты и состояния машин больше не нужны.</summary>
    public void Reset()
    {
        _trackers.Clear();
        _world.Clear();
    }

    /// <summary>Мировая Y центра машины на экране (машина стоит на <see cref="TrackConfig.CarScreenY"/>).</summary>
    public static float CarCenterWorldY(float distance) =>
        distance + TrackConfig.ScreenHeight - TrackConfig.CarScreenY - TrackConfig.CarHeight / 2f;

    /// <summary>Сравнивает состояние машины с прошлым кадром и запускает эффекты. Раз в кадр на машину.</summary>
    public void Update(IRacerView racer, double now)
    {
        if (!_trackers.TryGetValue(racer, out var tracker))
        {
            // первая встреча: запоминаем состояние, иначе на старте «сработают» уже собранные монеты
            _trackers.Add(racer, new Tracker { Flags = racer.Flags, Coins = racer.CoinsCollected, Bolide = racer.Bolide });
            return;
        }

        var flags = racer.Flags;
        var x = racer.CarX;
        var y = CarCenterWorldY(racer.Distance);
        var rear = y - TrackConfig.CarHeight / 2f + 4;

        if (flags.HasFlag(RacerFlags.Spinning) && !tracker.Flags.HasFlag(RacerFlags.Spinning))
            Add(tracker.Over, new Effect(_sparks, x, y + TrackConfig.CarHeight / 2f - 4, now, FollowsCar: false));

        var sliding = (flags & (RacerFlags.Spinning | RacerFlags.Skidding)) != 0;
        if (sliding && racer.Speed > 20 && now >= tracker.NextTrail)
        {
            tracker.NextTrail = now + TrailInterval;
            Add(tracker.Under, new Effect(_skid, x, rear + 6, now, FollowsCar: false));
            Add(tracker.Over, new Effect(_smoke, x + (Random.Shared.NextSingle() - 0.5f) * 10, rear, now, FollowsCar: false));
        }

        if (racer.CoinsCollected > tracker.Coins)
            Add(tracker.Over, new Effect(_coin, 0, 6, now, FollowsCar: true));
        if (racer.Bolide == BolidePhase.Caught && tracker.Bolide != BolidePhase.Caught)
            Add(tracker.Over, new Effect(_bolide, 0, 0, now, FollowsCar: true));
        if (flags.HasFlag(RacerFlags.Finished) && !tracker.Flags.HasFlag(RacerFlags.Finished))
            Add(tracker.Over, new Effect(_finish, 0, 10, now, FollowsCar: true));

        tracker.Flags = flags;
        tracker.Coins = racer.CoinsCollected;
        tracker.Bolide = racer.Bolide;
    }

    /// <summary>Искры от удара волка в препятствие (погоня в «Сельской местности»).</summary>
    public void WolfHit(float x, float worldY, double now) =>
        Add(_world, new Effect(_sparks, x, worldY, now, FollowsCar: false));

    /// <summary>Следы шин — под машинами.</summary>
    public void DrawUnder(DrawingContext context, int offsetX, float camera, IRacerView racer, double now)
    {
        if (_trackers.TryGetValue(racer, out var tracker))
            Draw(context, offsetX, camera, tracker.Under, racer, now);
    }

    /// <summary>Дым, искры, блёстки и конфетти — поверх машин.</summary>
    public void DrawOver(DrawingContext context, int offsetX, float camera, IRacerView racer, double now)
    {
        if (_trackers.TryGetValue(racer, out var tracker))
            Draw(context, offsetX, camera, tracker.Over, racer, now);
    }

    public void DrawWorld(DrawingContext context, int offsetX, float camera, double now) =>
        Draw(context, offsetX, camera, _world, racer: null, now);

    private static void Draw(DrawingContext context, int offsetX, float camera, List<Effect> effects, IRacerView? racer,
        double now)
    {
        effects.RemoveAll(effect => now - effect.Start >= effect.Animation.Duration);
        foreach (var effect in effects)
        {
            var frames = effect.Animation.Frames;
            var index = Math.Clamp((int)((now - effect.Start) / effect.Animation.FrameSeconds), 0, frames.Length - 1);
            var bitmap = frames[index];
            var (x, worldY) = effect.FollowsCar && racer is not null
                ? (racer.CarX + effect.X, CarCenterWorldY(racer.Distance) + effect.Y)
                : (effect.X, effect.Y);

            var size = bitmap.PixelSize;
            var screenY = TrackConfig.ScreenHeight - (worldY - camera);
            context.DrawImage(bitmap, new Rect(Math.Round(offsetX + x - size.Width / 2.0), Math.Round(screenY - size.Height / 2.0),
                size.Width, size.Height));
        }
    }

    private static void Add(List<Effect> list, Effect effect)
    {
        if (list.Count >= MaxEffectsPerRacer)
            list.RemoveAt(0);
        list.Add(effect);
    }

    private static Animation Load(string name, int count, int width, int height, double frameSeconds)
    {
        var frames = new Bitmap[count];
        for (var i = 0; i < count; i++)
            frames[i] = SpriteLoader.LoadScaled($"avares://RoadFighter.Client/Assets/Effects/{name}_{i + 1:00}.png",
                new PixelSize(width, height));
        return new Animation(frames, frameSeconds);
    }
}

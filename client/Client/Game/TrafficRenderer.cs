using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>
/// Спрайты всего, что движется по дороге: машины потока (в обе стороны), грязь и машины игроков.
/// Картинки грузятся один раз на тему, в размерах из <see cref="TrackLayout"/> — по ним же сервер считает
/// столкновения. Расстановку на каждый заезд даёт <see cref="RaceWorld"/> из Shared.
/// </summary>
public sealed class TrafficRenderer
{
    private readonly Bitmap[] _up;   // машина едет вверх (попутная)
    private readonly Bitmap[] _down; // машина едет вниз (встречная)
    private readonly Bitmap? _mud;
    private readonly Bitmap _bolide;
    private readonly Dictionary<byte, Bitmap> _players = [];
    private readonly bool _playerSpriteFacesUp;
    private readonly List<TrafficCar> _cars = [];
    private readonly List<MudPatch> _mudPatches = [];

    public TrafficRenderer(TrackConfig config)
    {
        var appearance = config.Appearance;
        var textures = appearance.TrafficTextures;
        var sizes = config.Layout.TrafficSprites;
        if (textures.Length != sizes.Count)
            throw new InvalidOperationException($"Трасса {config.Theme}: картинок машин {textures.Length}, а размеров в TrackLayout {sizes.Count}.");

        _up = new Bitmap[textures.Length];
        _down = new Bitmap[textures.Length];
        for (var i = 0; i < textures.Length; i++)
        {
            var (file, facesUp) = textures[i];
            var sprite = SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/cars/{file}", sizes[i]);
            var turned = SpriteLoader.Rotate180(sprite);
            (_up[i], _down[i]) = facesUp ? (sprite, turned) : (turned, sprite);
        }

        if (config.Layout.MudSprite is { } mudSize)
        {
            var mudTheme = appearance.MudTheme ?? config.Theme;
            _mud = SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{mudTheme}/objects/{appearance.MudTexture}", mudSize);
        }
        _playerSpriteFacesUp = appearance.PlayerSpriteFacesUp;
        _bolide = SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/cars/bolide.png",
            new SpriteSize(RaceRules.BolideWidth, RaceRules.BolideHeight), rotate180: !appearance.BolideFacesUp);
    }

    private static readonly IBrush BolideWarningBrush = new SolidColorBrush(Color.Parse("#F5B642"));
    private static readonly IBrush BolideWarningShade = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));

    /// <summary>
    /// Болид этой машины, пока он едет по трассе (появляется сзади и обгоняет). Пока он ещё под экраном —
    /// у нижнего края его полосы мигает стрелка: «сзади болид, перестройся к нему».
    /// </summary>
    public void DrawBolide(DrawingContext context, int offsetX, float distance, IRacerView racer, int laneX)
    {
        if (racer.Bolide != BolidePhase.Racing)
            return;

        var top = (int)Math.Floor(RaceRules.ScreenHeight + distance - racer.BolideY - RaceRules.BolideHeight);
        var center = offsetX + laneX;
        if (top >= RaceRules.ScreenHeight - 2)
        {
            if (Environment.TickCount64 / 150 % 2 == 0)
                return; // мигает
            const int bottom = RaceRules.ScreenHeight - 4;
            context.FillRectangle(BolideWarningShade, new Rect(center - 13, bottom - 22, 26, 24), 4);
            var arrow = new StreamGeometry();
            using (var g = arrow.Open())
            {
                g.BeginFigure(new Point(center, bottom - 20), true);
                g.LineTo(new Point(center + 10, bottom - 8));
                g.LineTo(new Point(center + 4, bottom - 8));
                g.LineTo(new Point(center + 4, bottom));
                g.LineTo(new Point(center - 4, bottom));
                g.LineTo(new Point(center - 4, bottom - 8));
                g.LineTo(new Point(center - 10, bottom - 8));
                g.EndFigure(true);
            }
            context.DrawGeometry(BolideWarningBrush, null, arrow);
            return;
        }

        var left = (int)Math.Round(center - RaceRules.BolideWidth / 2f);
        context.DrawImage(_bolide, new Rect(left, top, RaceRules.BolideWidth, RaceRules.BolideHeight));
    }

    public void PrepareSkin(byte number)
    {
        if (!_players.ContainsKey(number))
            _players.Add(number, SpriteLoader.LoadCropped(CarImages.GameUri(number), TrackConfig.CarHeight,
                rotate180: !_playerSpriteFacesUp));
    }

    /// <summary>Грязь половины экрана — под машинами.</summary>
    public void DrawMud(DrawingContext context, int offsetX, float distance, RaceWorld world)
    {
        if (_mud is not { } bitmap)
            return;

        world.Mud.Collect(_mudPatches, distance, distance + TrackConfig.ScreenHeight);
        foreach (var mud in _mudPatches)
            context.DrawImage(bitmap, new Rect(offsetX + mud.X, ScreenY(mud.WorldY, mud.Height, distance), mud.Width, mud.Height));
    }

    /// <summary>Поток машин половины экрана в момент <paramref name="time"/> от старта заезда.</summary>
    private const double MaxLaneChangeTilt = 0.18; // радианы

    public void DrawTraffic(DrawingContext context, int offsetX, float distance, RaceWorld world, float time)
    {
        world.Traffic.Collect(_cars, distance, distance + TrackConfig.ScreenHeight, time);
        foreach (var car in _cars)
        {
            var bitmap = car.Oncoming ? _down[car.Sprite] : _up[car.Sprite];
            var x = (int)Math.Round(offsetX + car.X - car.Width / 2f);
            var rect = new Rect(x, ScreenY(car.WorldY, car.Height, distance), car.Width, car.Height);
            if (car.Turn == 0)
            {
                context.DrawImage(bitmap, rect);
                continue;
            }

            // при перестроении машина слегка поворачивает нос в сторону новой полосы (до ~10°)
            var center = rect.Center;
            var rotation = Matrix.CreateTranslation(-center.X, -center.Y) * Matrix.CreateRotation(car.Turn * MaxLaneChangeTilt)
                * Matrix.CreateTranslation(center.X, center.Y);
            using (context.PushTransform(rotation))
                context.DrawImage(bitmap, rect);
        }
    }

    /// <summary>
    /// Машина игрока на своей половине. Пока её крутит после удара — вращается, на грязи — виляет,
    /// пока неуязвима — мигает. <paramref name="clock"/> — секунды для анимации.
    /// </summary>
    public void DrawPlayer(DrawingContext context, int offsetX, float carX, RacerFlags flags, double clock, byte skin,
        float distanceFromCamera = 0)
    {
        if (flags.HasFlag(RacerFlags.Blinking) && (int)(clock * 12) % 2 == 1)
            return;

        var sprite = _players[skin];
        var width = sprite.PixelSize.Width;
        var height = sprite.PixelSize.Height;
        var centerX = offsetX + carX;
        var top = TrackConfig.CarScreenY - MathF.Round(distanceFromCamera);
        var centerY = top + height / 2.0;

        var angle = flags.HasFlag(RacerFlags.Spinning) ? clock * 4 * Math.PI // два оборота в секунду
            : flags.HasFlag(RacerFlags.Skidding) ? Math.Sin(clock * 14) * 0.35
            : 0;

        using (context.PushTransform(
                   Matrix.CreateTranslation(-centerX, -centerY) * Matrix.CreateRotation(angle) * Matrix.CreateTranslation(centerX, centerY)))
        {
            context.DrawImage(sprite, new Rect((int)Math.Round(centerX - width / 2.0), top, width, height));
        }
    }

    /// <summary>Мировая Y низа объекта → Y его верха на экране (целое — иначе спрайты дрожат).</summary>
    private static int ScreenY(float worldY, int height, float distance) =>
        (int)Math.Floor(TrackConfig.ScreenHeight - (worldY - distance) - height);
}

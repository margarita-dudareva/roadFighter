using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace RoadFighter.Client.Game;

/// <summary>
/// Игровое поле: холст 640×360, растянутый на всё окно (с сохранением пропорций 16:9) без сглаживания,
/// чёрные полосы только если окно не 16:9. Слева игрок 1, справа игрок 2 — каждая половина рисуется одной функцией.
/// Временное управление: игрок 1 — стрелки, игрок 2 — WASD, R — заново.
/// </summary>
public sealed class GameView : Control
{
    private readonly TrackConfig _config = new();
    private readonly PlayerRace[] _players;
    private readonly HashSet<Key> _pressed = new();
    private ScrollingTrack? _track;
    private DecorRenderer? _decor;
    private ObstacleRenderer? _obstacleRenderer;
    private RaceObstacle[] _obstacles = [];
    private bool _loopActive;
    private TimeSpan? _lastFrame;

    public GameView()
    {
        _players = new[] { new PlayerRace(_config), new PlayerRace(_config) };
        Focusable = true;
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.R) Restart();
            _pressed.Add(e.Key);
        };
        KeyUp += (_, e) => _pressed.Remove(e.Key);
        LostFocus += (_, _) => _pressed.Clear();
    }

    /// <summary>Начать заезд заново: оба игрока на старте.</summary>
    public void Restart()
    {
        _track ??= new ScrollingTrack(_config);
        _decor ??= new DecorRenderer(_config);
        _obstacleRenderer ??= new ObstacleRenderer(_config);
        _obstacles = ObstacleSpawner.Generate(_config, _obstacleRenderer.Sprites, Random.Shared.Next());
        foreach (var player in _players)
            player.Reset(_obstacles);
        Focus();
        InvalidateVisual();
        StartLoop();
    }

    private void StartLoop()
    {
        if (_loopActive || TopLevel.GetTopLevel(this) is not { } top)
            return;
        _loopActive = true;
        _lastFrame = null;
        top.RequestAnimationFrame(Tick);
    }

    private void Tick(TimeSpan now)
    {
        if (!IsVisible || TopLevel.GetTopLevel(this) is not { } top)
        {
            _loopActive = false;
            return;
        }

        var dt = _lastFrame is { } last ? (float)Math.Clamp((now - last).TotalSeconds, 0, 0.05) : 0f;
        _lastFrame = now;

        _players[0].Update(dt, ReadInput(Key.Up, Key.Down, Key.Left, Key.Right));
        _players[1].Update(dt, ReadInput(Key.W, Key.S, Key.A, Key.D));

        InvalidateVisual();
        top.RequestAnimationFrame(Tick);
    }

    private RaceInput ReadInput(Key up, Key down, Key left, Key right) =>
        new(_pressed.Contains(up), _pressed.Contains(down),
            (_pressed.Contains(right) ? 1 : 0) - (_pressed.Contains(left) ? 1 : 0));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (_track is null)
            return;

        // Масштаб подбирается под окно (может быть дробным), пропорции 16:9 сохраняются:
        // в окне 16:9 картинка занимает весь экран, иначе остаются чёрные полосы.
        var scale = Math.Min(Bounds.Width / TrackConfig.ScreenWidth, Bounds.Height / TrackConfig.ScreenHeight);
        var x = (Bounds.Width - TrackConfig.ScreenWidth * scale) / 2;
        var y = (Bounds.Height - TrackConfig.ScreenHeight * scale) / 2;

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
        using (context.PushClip(new Rect(0, 0, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight)))
        {
            DrawHalf(context, 0, _players[0], Brushes.Red);
            DrawHalf(context, TrackConfig.HalfWidth, _players[1], Brushes.DodgerBlue);
        }
    }

    /// <summary>Рисует дорогу, декор, препятствия, машину и HUD на половине игрока.</summary>
    private void DrawHalf(DrawingContext context, int offsetX, PlayerRace player, IBrush carBrush)
    {
        using var _ = context.PushClip(new Rect(offsetX, 0, TrackConfig.HalfWidth, TrackConfig.ScreenHeight));
        _track!.Draw(context, offsetX, player.Distance);
        _decor!.Draw(context, offsetX, player.Distance);
        _obstacleRenderer!.Draw(context, offsetX, player.Distance, _obstacles);

        var carX = offsetX + (int)Math.Round(player.CarX - TrackConfig.CarWidth / 2f);
        context.FillRectangle(carBrush, new Rect(carX, TrackConfig.CarScreenY, TrackConfig.CarWidth, TrackConfig.CarHeight));

        var text = player.Finished
            ? $"ФИНИШ {player.RaceTime:F2} c"
            : $"{player.Speed / PlayerRace.MaxSpeed * 100:F0}%  {player.RaceTime:F1} c";
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, 14, Brushes.White);
        context.DrawText(formatted, new Point(offsetX + 6, 4));
    }
}

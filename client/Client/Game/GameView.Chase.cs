using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Client.Audio;
using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>Игровое поле, часть «погоня»: волк, его тараны и общая дорога «Сельской местности».</summary>
public sealed partial class GameView
{
    /// <summary>
    /// Фаза тарана волка. Расписание то же, что у сервера (<see cref="WolfChaseCourse.RamPhaseAt"/> по seed и времени),
    /// поэтому предупреждение не ждёт сети. Полоса тарана — у задней машины в начале прицеливания, как на сервере.
    /// </summary>
    private WolfRamPhase CurrentRamPhase()
    {
        var active = _chaseCourse is not null && _chaseState is { Caught: false } wolf
            && wolf.Hits < _config!.Layout.WolfHitsToFinish
            && _phase is Phase.Racing or Phase.Offline or Phase.Watching;
        var phase = active ? _chaseCourse!.RamPhaseAt(WorldTime) : WolfRamPhase.None;
        if (phase == WolfRamPhase.Aiming && _shownRamPhase != WolfRamPhase.Aiming && _observedRacers.Length > 0)
        {
            _ramLaneX = _observedRacers.MinBy(entry => entry.View.Distance).View.CarX;
            SoundSystem.Instance.Play(Sfx.RamWarning);
        }
        _shownRamPhase = phase;
        return phase;
    }

    /// <summary>Красная полоса перед волком: туда он рванёт. Пока целится — мигает, во время рывка — ярче.</summary>
    private void DrawRamLane(DrawingContext context, int roadX, float camera, WolfRamPhase phase, double now)
    {
        if (phase is not (WolfRamPhase.Aiming or WolfRamPhase.Charging))
            return;

        var alpha = phase == WolfRamPhase.Charging ? 110 : (byte)(40 + 50 * (0.5 + 0.5 * Math.Sin(now * 12)));
        var brush = new SolidColorBrush(Color.FromArgb((byte)alpha, 224, 58, 46));
        var wolfTop = TrackConfig.CarScreenY - Math.Round(_renderedWolfDistance - camera);
        const int width = 28, length = 150;
        context.FillRectangle(brush, new Rect(roadX + _ramLaneX - width / 2.0, wolfTop - length, width, length + WolfChaseCourse.WolfSize.Height));
    }

    private static Bitmap LoadWolf(TrackConfig config, string file) =>
        SpriteLoader.LoadCropped($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/cars/{file}", WolfChaseCourse.WolfSize);

    /// <summary>
    /// Волк: кадры езды по кругу (крутятся колёса), после каждого его столкновения — полсекунды кадр удара
    /// со звёздами и искры у капота.
    /// </summary>
    private void DrawWolf(DrawingContext context, int roadX, float camera, double now)
    {
        var hits = _chaseState?.Hits ?? 0;
        if (hits > _shownWolfHits)
        {
            _wolfHitUntil = now + 0.5;
            var front = _renderedWolfDistance + TrackConfig.ScreenHeight - TrackConfig.CarScreenY;
            _effects.Value.WolfHit(_renderedWolfX, front, now);
            SoundSystem.Instance.Play(Sfx.WolfHit);
        }
        _shownWolfHits = hits;

        var sprite = now < _wolfHitUntil && _wolfHitSprite is not null ? _wolfHitSprite
            : _wolfFrames.Length > 0 ? _wolfFrames[(int)(now * 12) % _wolfFrames.Length]
            : null;
        if (sprite is null)
            return;

        var wolfY = TrackConfig.CarScreenY - Math.Round(_renderedWolfDistance - camera);
        context.DrawImage(sprite, new Rect(roadX + _renderedWolfX - sprite.PixelSize.Width / 2.0, wolfY,
            sprite.PixelSize.Width, sprite.PixelSize.Height));
    }

    /// <summary>Общая камера и шкала волка для сельской погони.</summary>
    private void DrawWolfChase(DrawingContext context)
    {
        const int roadX = (TrackConfig.ScreenWidth - TrackConfig.PieceWidth) / 2;
        var scale = Math.Min(Bounds.Width / TrackConfig.ScreenWidth, Bounds.Height / TrackConfig.ScreenHeight);
        var x = (Bounds.Width - TrackConfig.ScreenWidth * scale) / 2;
        var y = (Bounds.Height - TrackConfig.ScreenHeight * scale) / 2;
        using var field = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
        using var screen = context.PushClip(new Rect(0, 0, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight));

        var rear = _observedRacers.Min(entry => entry.View.Distance);
        var camera = Math.Max(0, Math.Min(rear - 23, _renderedWolfDistance + 35));
        var ramPhase = CurrentRamPhase();
        context.FillRectangle(ChaseSidebarBrush, new Rect(0, 0, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight));
        using (context.PushClip(new Rect(roadX, 0, TrackConfig.PieceWidth, TrackConfig.ScreenHeight)))
        {
            _track!.Draw(context, roadX, camera);
            _decor!.Draw(context, roadX, camera, WorldTime);
            _obstacleRenderer!.DrawChase(context, roadX, camera, _chaseCourse!, _chaseState?.FrontDistance ?? 0);

            var now = Now;
            foreach (var (_, view) in _observedRacers)
            {
                _effects.Value.Update(view, now);
                _effects.Value.DrawUnder(context, roadX, camera, view, now);
            }

            DrawRamLane(context, roadX, camera, ramPhase, now);
            DrawWolf(context, roadX, camera, now);

            foreach (var (participant, view) in _observedRacers)
            {
                _traffic!.DrawPlayer(context, roadX, view.CarX, view.Flags, now, participant.SkinNumber, view.Distance - camera);
                _effects.Value.DrawOver(context, roadX, camera, view, now);
            }
            _effects.Value.DrawWorld(context, roadX, camera, now);
        }

        var layout = _config!.Layout;
        for (var index = 0; index < _observedRacers.Length; index++)
        {
            var (participant, view) = _observedRacers[index];
            using var row = context.PushTransform(Matrix.CreateTranslation(24, index * 75));
            bool? lowGear = _phase is Phase.Watching or Phase.Results ? null
                : _offlineChase is not null ? (index == 0 ? _lowGear : _offlineSolo ? null : _secondLowGear)
                : participant.Login == _myName ? _lowGear : null;
            DrawRaceHud(context, 0, view, participant.Login, layout, coinsTotal: 0, lowGear); // в погоне монет нет
        }

        var hits = _chaseState?.Hits ?? 0;
        var right = TrackConfig.ScreenWidth - roadX + 30;
        context.FillRectangle(ShadeBrush, new Rect(right, 6, 116, 72), 4);
        DrawText(context, "Волк", right + 8, 11, 14, Brushes.White);
        DrawText(context, $"Столкновения {hits}/{layout.WolfHitsToFinish}", right + 8, 35, 10, Brushes.White);
        DrawProgressBar(context, new Rect(right + 8, 58, 100, 5), (float)hits / layout.WolfHitsToFinish);
        if (ramPhase is WolfRamPhase.Aiming or WolfRamPhase.Charging)
        {
            // прицеливание мигает, рывок — сплошная плашка
            if (ramPhase == WolfRamPhase.Charging || (int)(Now * 6) % 2 == 0)
                context.FillRectangle(RamWarningBrush, new Rect(right, 84, 116, 44), 4);
            DrawText(context, "ТАРАН!", right + 8, 87, 15, Brushes.White);
            DrawText(context, "Уйди с красной полосы", right + 8, 110, 10, Brushes.White);
        }
        else if (_phase == Phase.Countdown || hits == 0)
        {
            var hint = Format("Сверни перед препятствием. Касание волка завершает погоню. Красная полоса — волк идёт на таран, уйди с неё.",
                10, Brushes.LightGray);
            hint.MaxTextWidth = 110;
            context.DrawText(hint, new Point(right + 4, 90));
        }

        DrawBanner(context);
        DrawMutedBadge(context, TrackConfig.ScreenWidth);
        DrawNetworkBadge(context);
        if (_phase == Phase.Watching)
            DrawWatchingBadge(context, TrackConfig.ScreenWidth, TrackConfig.ScreenHeight);
        else if (_opponentLeft && _phase != Phase.Results)
            DrawText(context, "Напарник вышел", 30, 85, 11, Brushes.White);
        DrawChat(context);
        if (_phase == Phase.Results)
            DrawResults(context, title: _chaseState?.Caught == true ? "Волк догнал машину" : "Волк остановлен",
                exitHint: _myUserId == 0 ? "Enter — к списку игр" : "Enter — в лобби");
    }
}

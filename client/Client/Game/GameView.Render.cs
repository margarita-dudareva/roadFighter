using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RoadFighter.Client.Audio;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>Игровое поле, часть «отрисовка»: половины экрана, панель заезда, отсчёт и подсказки, чат, окно итогов.</summary>
public sealed partial class GameView
{
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Black, new Rect(Bounds.Size));
        if (IsWolfChase && _observedRacers.Length > 0)
        {
            DrawWolfChase(context);
            return;
        }
        if (_observedRacers.Length > 0)
        {
            DrawObservedRace(context);
            return;
        }
        if (_world is null || _me is null)
            return;

        // Масштаб подбирается под одну или две половины с сохранением пропорций.
        var solo = _phase == Phase.Offline && _offlineSecond is null;
        var screenWidth = solo ? TrackConfig.HalfWidth : TrackConfig.ScreenWidth;
        var scale = Math.Min(Bounds.Width / screenWidth, Bounds.Height / TrackConfig.ScreenHeight);
        var x = (Bounds.Width - screenWidth * scale) / 2;
        var y = (Bounds.Height - TrackConfig.ScreenHeight * scale) / 2;
        var time = WorldTime;

        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y)))
        using (context.PushClip(new Rect(0, 0, screenWidth, TrackConfig.ScreenHeight)))
        {
            DrawHalf(context, 0, _me, _myName, time, _myRaceSkin, _phase == Phase.Watching ? null : _lowGear);
            if (!solo)
            {
                DrawHalf(context, TrackConfig.HalfWidth, (IRacerView?)_offlineSecond ?? _opponent!, _opponentName, time, _opponentRaceSkin,
                    _offlineSecond is null ? null : _secondLowGear);
                context.FillRectangle(Brushes.Black, new Rect(TrackConfig.HalfWidth - 1, 0, 2, TrackConfig.ScreenHeight));
            }

            if (_opponentLeft && _phase != Phase.Results)
                DrawText(context, "Соперник вышел", TrackConfig.HalfWidth * 1.5, 150, 16, Brushes.White, centered: true);
            else if (_phase == Phase.Racing && _opponent is { } rival && _me is { } mine
                     && rival.Flags.HasFlag(RacerFlags.Finished) && !mine.Flags.HasFlag(RacerFlags.Finished))
                DrawText(context, $"{_opponentName} уже на финише — доезжайте", TrackConfig.HalfWidth / 2.0, 104, 11,
                    Brushes.Gold, centered: true);

            DrawBanner(context, screenWidth);
            DrawMutedBadge(context, screenWidth);
            DrawNetworkBadge(context);
            DrawChat(context);
            if (_phase == Phase.Results)
                DrawResults(context);
        }
    }

    private void DrawObservedRace(DrawingContext context)
    {
        var columns = Math.Min(2, _observedRacers.Length);
        var rows = (_observedRacers.Length + columns - 1) / columns;
        var width = columns * TrackConfig.HalfWidth;
        var height = rows * TrackConfig.ScreenHeight;
        var scale = Math.Min(Bounds.Width / width, Bounds.Height / height);
        var x = (Bounds.Width - width * scale) / 2;
        var y = (Bounds.Height - height * scale) / 2;
        using var field = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
        for (var i = 0; i < _observedRacers.Length; i++)
        {
            var (participant, view) = _observedRacers[i];
            var offsetX = i % columns * TrackConfig.HalfWidth;
            var offsetY = i / columns * TrackConfig.ScreenHeight;
            using var row = context.PushTransform(Matrix.CreateTranslation(0, offsetY));
            DrawHalf(context, offsetX, view, participant.Login, WorldTime, participant.SkinNumber);
            context.FillRectangle(Brushes.Black, new Rect(offsetX, 0, 1, TrackConfig.ScreenHeight));
            context.FillRectangle(Brushes.Black, new Rect(offsetX, 0, TrackConfig.HalfWidth, 1));
        }

        if (_phase == Phase.Results)
        {
            DrawResults(context, width, height, "Enter — к списку игр");
        }
        else
        {
            DrawWatchingBadge(context, width, height);
        }
        DrawMutedBadge(context, width);
        DrawNetworkBadge(context);
    }

    /// <summary>Рисует дорогу, препятствия, машины и данные заезда.</summary>
    private void DrawHalf(DrawingContext context, int offsetX, IRacerView racer, string name, float time, byte skin,
        bool? lowGear = null)
    {
        using var _ = context.PushClip(new Rect(offsetX, 0, TrackConfig.HalfWidth, TrackConfig.ScreenHeight));
        _track!.Draw(context, offsetX, racer.Distance, racer.Speed);
        _traffic!.DrawMud(context, offsetX, racer.Distance, _world!);
        var now = Now;
        _effects.Value.Update(racer, now);
        _effects.Value.DrawUnder(context, offsetX, racer.Distance, racer, now);
        _decor!.Draw(context, offsetX, racer.Distance, time);
        _coinRenderer.Value.Draw(context, offsetX, racer.Distance, _world!.Coins, racer.CoinTaken);
        _obstacleRenderer!.Draw(context, offsetX, racer.Distance, _world!.Obstacles, racer.ObstacleX);
        _traffic.DrawTraffic(context, offsetX, racer.Distance, _world, time);
        _traffic.DrawBolide(context, offsetX, racer.Distance, racer, _world.BolideX);
        _traffic.DrawPlayer(context, offsetX, racer.CarX, racer.Flags, now, skin);
        _effects.Value.DrawOver(context, offsetX, racer.Distance, racer, now);

        DrawRaceHud(context, offsetX, racer, name, _world.Layout, _world.Coins.Count, lowGear);
    }

    private static void DrawRaceHud(DrawingContext context, int offsetX, IRacerView racer, string name, TrackLayout layout,
        int coinsTotal, bool? lowGear = null)
    {
        const int maxPanelWidth = 104, padding = 6, top = 6;
        var panelHeight = coinsTotal > 0 ? 86 : 72;
        const int leftMargin = 6, roadGap = 4;
        var panelWidth = Math.Min(maxPanelWidth, layout.RoadLeft - leftMargin - roadGap);
        var barWidth = panelWidth - 2 * padding;
        if (barWidth <= 0)
            return;

        var left = offsetX + leftMargin;
        var x = left + padding;
        var panel = new Rect(left, top, panelWidth, panelHeight);
        context.FillRectangle(ShadeBrush, panel, 4);
        using var clip = context.PushClip(panel);

        var playerName = Format(name, 12, Brushes.White);
        playerName.MaxTextWidth = barWidth;
        playerName.MaxLineCount = 1;
        playerName.Trimming = TextTrimming.CharacterEllipsis;
        context.DrawText(playerName, new Point(x, top + 5));

        var speed = racer.Speed * KilometersPerHourPerPixelPerSecond;
        DrawText(context, $"{speed:F0} км/ч", x, top + 21, 14, Brushes.White);
        if (lowGear is { } low) // передачу знаем только у своих машин: в снапшоте её нет
            DrawText(context, low ? "1" : "2", left + panelWidth - padding - 8, top + 23, 12, low ? Brushes.Orange : Brushes.LightGray);

        var finished = racer.Flags.HasFlag(RacerFlags.Finished);
        if (!layout.HasWolfChase)
        {
            var progress = finished ? 1f : Math.Clamp(
                (racer.Distance - RaceRules.StartDistance) / (layout.FinishDistance - RaceRules.StartDistance), 0f, 1f);
            DrawProgressBar(context, new Rect(x, top + 43, barWidth, 5), progress);
        }

        var time = Tracks.FormatTime((int)Math.Round(racer.RaceTime * 1000));
        DrawText(context, $"{(finished ? "Финиш" : "Время")} {time}", x, top + (layout.HasWolfChase ? 46 : 53), 11, Brushes.White);
        if (coinsTotal > 0)
            DrawText(context, $"Монеты {racer.CoinsCollected}/{coinsTotal}", x, top + 67, 11, Brushes.Gold);
    }

    private static void DrawProgressBar(DrawingContext context, Rect bar, float progress)
    {
        context.FillRectangle(ProgressTrackBrush, bar, 2);
        if (progress > 0)
            context.FillRectangle(Brushes.Gold, bar.WithWidth(bar.Width * progress), 2);
    }

    /// <summary>Отсчёт «3, 2, 1» до старта, «СТАРТ!» в первую секунду заезда и подсказка по управлению.</summary>
    private void DrawBanner(DrawingContext context, double width = TrackConfig.ScreenWidth)
    {
        string? text = null;
        double pop = 0, opacity = 1;
        if (_phase == Phase.Countdown)
        {
            var left = _countdownEnd - Now;
            text = Math.Max(1, (int)Math.Ceiling(left)).ToString(CultureInfo.InvariantCulture);
            pop = left - Math.Floor(left); // каждая цифра «выскакивает» крупной и за секунду садится на место
        }
        else if (_phase == Phase.Racing && Now - _raceStart < GoBannerSeconds)
        {
            text = "СТАРТ!";
            opacity = 1 - (Now - _raceStart) / GoBannerSeconds;
        }

        if (text is not null)
        {
            using var fade = context.PushOpacity(Math.Clamp(opacity, 0, 1));
            var size = 48 * (1 + 0.45 * pop * pop);
            DrawText(context, text, width / 2, 144 - size / 2, size, Brushes.Gold, centered: true);
        }
        DrawControlsHint(context, width);
    }

    /// <summary>
    /// Управление на отсчёте и первые секунды заезда (потом гаснет). Один игрок — WASD или стрелки по выбору;
    /// двое за одной клавиатурой — WASD над левой половиной, стрелки над правой.
    /// </summary>
    private void DrawControlsHint(DrawingContext context, double width)
    {
        var shown = _phase switch
        {
            Phase.Countdown => 0,
            Phase.Racing or Phase.Offline => Now - _raceStart,
            _ => double.MaxValue,
        };
        if (shown >= ControlsHintSeconds)
            return;

        using var fade = context.PushOpacity(Math.Clamp(ControlsHintSeconds - shown, 0, 1));
        using var smooth = context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality });
        var (wasd, arrows) = _keyIcons.Value;
        const double top = 186, icon = 36;

        if (TwoLocalPlayers)
        {
            DrawKeysCard(context, wasd, width * 0.25, top, "Левый Shift — передача");
            DrawKeysCard(context, arrows, width * 0.75, top, "Правый Shift — передача");
            return;
        }

        var center = width / 2;
        context.FillRectangle(ShadeBrush, new Rect(center - 112, top, 224, 70), 6);
        context.DrawImage(wasd, new Rect(center - 22 - icon, top + 2, icon, icon));
        DrawText(context, "или", center, top + 13, 10, Brushes.White, centered: true);
        context.DrawImage(arrows, new Rect(center + 22, top + 2, icon, icon));
        DrawText(context, "Пробел — передача 1/2", center, top + 40, 10, Brushes.White, centered: true);
        DrawText(context, _phase == Phase.Offline ? "M — звук · N — музыка" : "Enter — чат · M — звук · N — музыка",
            center, top + 54, 9, Brushes.LightGray, centered: true);
    }

    private static void DrawKeysCard(DrawingContext context, Bitmap keys, double center, double top, string gear)
    {
        const double icon = 36;
        context.FillRectangle(ShadeBrush, new Rect(center - 70, top, 140, 70), 6);
        context.DrawImage(keys, new Rect(center - icon / 2, top + 2, icon, icon));
        DrawText(context, gear, center, top + 40, 9, Brushes.White, centered: true);
        DrawText(context, "M — звук · N — музыка", center, top + 54, 9, Brushes.LightGray, centered: true);
    }

    /// <summary>
    /// Под панелью своей машины — каким протоколом сейчас идут ввод и снапшоты (режим задаётся флагами
    /// <c>--tcp</c> / <c>--udp</c>). В офлайн-тренировке сети нет — надписи тоже.
    /// </summary>
    private void DrawNetworkBadge(DrawingContext context)
    {
        if (_phase is not (Phase.Countdown or Phase.Racing or Phase.Watching) || NetworkStatus is not { } status)
            return;

        var text = Format(status(), 8, Brushes.White);
        var box = new Rect(6, 96, text.Width + 8, text.Height + 2);
        context.FillRectangle(ShadeBrush, box, 3);
        context.DrawText(text, new Point(box.X + 4, box.Y + 1));
    }

    private static void DrawMutedBadge(DrawingContext context, double width)
    {
        var text = SoundSystem.Instance switch
        {
            { Available: false } => null,
            { Muted: true } => "Звук выключен (M)",
            { MusicEnabled: false } => "Музыка выключена (N)",
            _ => null,
        };
        if (text is not null)
            DrawText(context, text, width / 2, 4, 9, Brushes.LightGray, centered: true);
    }

    private void DrawChat(DrawingContext context)
    {
        var now = Now;
        _chat.RemoveAll(line => now - line.Time > ChatLineSeconds);
        // снизу оставляем место под строку ввода чата (она поверх поля, в LobbyWindow)
        var y = TrackConfig.ScreenHeight - 22 - _chat.Count * 12;
        foreach (var (text, time) in _chat)
        {
            // последние полторы секунды строка плавно гаснет, а не пропадает рывком
            var left = ChatLineSeconds - (now - time);
            using var fade = context.PushOpacity(Math.Clamp(left / ChatFadeSeconds, 0, 1));
            var formatted = Format(text, 9, Brushes.White);
            context.FillRectangle(ChatBrush, new Rect(2, y - 1, formatted.Width + 8, 12), 3);
            context.DrawText(formatted, new Point(6, y));
            y += 12;
        }
    }

    /// <summary>Плашка режима зрителя: мигающая «запись» и подсказка, как выйти.</summary>
    private void DrawWatchingBadge(DrawingContext context, double width, double height)
    {
        var label = Format("НАБЛЮДЕНИЕ · Esc — выйти", 11, Brushes.White);
        var left = (width - label.Width) / 2 + 6;
        context.FillRectangle(ShadeBrush, new Rect(left - 19, height - 24, label.Width + 27, 20), 10);
        if ((int)(Now * 2) % 2 == 0)
            context.DrawEllipse(RamWarningBrush, null, new Point(left - 9, height - 14), 4, 4);
        context.DrawText(label, new Point(left, height - 21));
    }

    private void DrawResults(DrawingContext context, int screenWidth = TrackConfig.ScreenWidth,
        int screenHeight = TrackConfig.ScreenHeight, string exitHint = "Enter — в лобби", string title = "Итоги заезда")
    {
        const double width = 420, lineHeight = 20;
        var height = 62 + _results.Count * lineHeight;
        var left = (screenWidth - width) / 2;
        var top = (screenHeight - height) / 2;

        // окно итогов проявляется и чуть всплывает (за 0,3 с), поле под ним затемняется
        var appear = Math.Clamp((Now - _resultsShownAt) / ResultsAppearSeconds, 0, 1);
        var eased = 1 - Math.Pow(1 - appear, 3);
        using var fade = context.PushOpacity(eased);
        context.FillRectangle(ShadeBrush, new Rect(0, 0, screenWidth, screenHeight));
        using var slide = context.PushTransform(Matrix.CreateTranslation(0, (1 - eased) * 14));

        var panel = new Rect(left, top, width, height);
        context.DrawRectangle(ResultsPanelBrush, ResultsBorderPen, panel, 6, 6);
        DrawText(context, title, screenWidth / 2.0, top + 8, 17, Brushes.Gold, centered: true);
        for (var i = 0; i < _results.Count; i++)
        {
            var rowTop = top + 34 + i * lineHeight;
            if (i % 2 == 0)
                context.FillRectangle(ResultsStripeBrush, new Rect(left + 8, rowTop - 2, width - 16, lineHeight), 3);
            var mine = _myName.Length > 0 && _results[i].Contains(_myName, StringComparison.Ordinal);
            DrawText(context, _results[i], left + 16, rowTop, 12, mine ? MyResultBrush : Brushes.White);
        }

        var hint = Format(exitHint, 10, Brushes.White);
        var hintLeft = (screenWidth - hint.Width) / 2;
        context.FillRectangle(ResultsStripeBrush, new Rect(hintLeft - 10, top + height - 22, hint.Width + 20, 16), 8);
        context.DrawText(hint, new Point(hintLeft, top + height - 21));
    }

    private static void DrawText(DrawingContext context, string text, double x, double y, double size, IBrush brush, bool centered = false)
    {
        var formatted = Format(text, size, brush);
        context.DrawText(formatted, new Point(centered ? x - formatted.Width / 2 : x, y));
    }

    private static FormattedText Format(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface.Default, size, brush);
}

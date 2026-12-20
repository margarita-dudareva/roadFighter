using RoadFighter.Client.Audio;
using RoadFighter.Shared.Game;

namespace RoadFighter.Client.Game;

/// <summary>Игровое поле, часть «звук»: чьи машины слышно, звуки событий и гул моторов.</summary>
public sealed partial class GameView
{
    /// <summary>
    /// Чьи машины слышно: своя (в офлайне вдвоём — обе), у зрителя — первая из показанных.
    /// Соперника не слышно, иначе его удары путаются со своими.
    /// </summary>
    private (IRacerView? First, IRacerView? Second) AudibleRacers()
    {
        if (_observedRacers.Length == 0)
            return (_me, _offlineSecond);
        if (_phase == Phase.Watching)
            return (_observedRacers[0].View, null);

        IRacerView? mine = null, second = null;
        foreach (var (participant, view) in _observedRacers)
        {
            // на отсчёте погони участники ещё временные (id 1 и 2), поэтому сверяем и по логину
            if (participant.UserId == _myUserId || participant.Login == _myName)
                mine ??= view;
            else if (_offlineChase is not null && !_offlineSolo)
                second = view;
        }
        return (mine, second);
    }

    private void OnRaceEvent(IRacerView racer, EffectsRenderer.RaceEvent raceEvent)
    {
        var (first, second) = AudibleRacers();
        if (!ReferenceEquals(racer, first) && !ReferenceEquals(racer, second))
            return;
        // финиш погони озвучивает ShowResults: там ясно, пойман ли волк
        if (raceEvent == EffectsRenderer.RaceEvent.Finish && IsWolfChase)
            return;

        var sound = SoundSystem.Instance;
        switch (raceEvent)
        {
            case EffectsRenderer.RaceEvent.Crash: sound.Play(Sfx.Crash); break;
            case EffectsRenderer.RaceEvent.Bump: sound.Play(Sfx.Bump, volume: 0.8f); break;
            case EffectsRenderer.RaceEvent.Skid: sound.Play(Sfx.Skid, volume: 0.6f); break;
            // монеты в ряду идут подряд — чуть разная высота, чтобы не звенело одной нотой
            case EffectsRenderer.RaceEvent.Coin: sound.Play(Sfx.Coin, volume: 0.6f, pitch: 1f + racer.CoinsCollected % 3 * 0.06f); break;
            case EffectsRenderer.RaceEvent.Bolide: sound.Play(Sfx.Bolide); break;
            case EffectsRenderer.RaceEvent.Finish: sound.Play(Sfx.Finish); break;
        }
    }

    /// <summary>Каждый кадр: сигналы отсчёта и моторы (высота тона — от скорости машины).</summary>
    private void UpdateSound()
    {
        var sound = SoundSystem.Instance;
        if (!sound.Available)
            return;

        if (_phase == Phase.Countdown)
        {
            var number = Math.Max(1, (int)Math.Ceiling(_countdownEnd - Now));
            if (number != _shownCountdown)
            {
                _shownCountdown = number;
                sound.Play(Sfx.Countdown);
            }
        }

        if (_phase is Phase.Results or Phase.Idle)
        {
            sound.StopEngines();
            return;
        }

        var (first, second) = AudibleRacers();
        var volume = _phase == Phase.Watching ? 0.2f : 0.35f;
        sound.SetEngine(0, first is null ? null : first.Speed / CarStats.Base.MaxSpeed, volume);
        sound.SetEngine(1, second is null ? null : second.Speed / CarStats.Base.MaxSpeed, 0.25f);
    }
}

using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Client.Game;

/// <summary>Загружает общий профиль трассы для клиентского заезда и формирует путь к фону.</summary>
internal static class TrackProfiles
{
    public static bool IsAvailable(Track track) => TrackLayout.IsAvailable(track);

    /// <param name="trackPieces">Длина трассы от сервера (RaceStarted); по умолчанию — обычная.</param>
    public static TrackConfig Create(Track track, int seed, int? trackPieces = null) => new()
    {
        Layout = TrackLayout.For(track, trackPieces),
        Appearance = TrackProfile.ForRace(track).Appearance,
        Seed = seed,
    };

    public static Uri TextureUri(TrackConfig config, string file) =>
        new($"avares://RoadFighter.Client/Assets/Road/{config.Theme}/track/{file}");
}

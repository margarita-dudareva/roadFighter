using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

/// <summary>Базовый профиль трассы. Описание графики использует клиент, геометрию — клиент и сервер.</summary>
public abstract class TrackProfile
{
    private static readonly TrackProfile Suburbs = new SuburbsTrackProfile();
    private static readonly Dictionary<Track, TrackProfile> Profiles = new TrackProfile[]
    {
        Suburbs,
        new ForestTrackProfile(),
        new BridgeTrackProfile(),
        new BeachTrackProfile(),
        new MountainTrackProfile(),
        new CountrysideTrackProfile(),
    }.ToDictionary(profile => profile.Id);

    public abstract Track Id { get; }
    public abstract TrackAppearance Appearance { get; }
    public virtual bool IsAvailable => false;

    public static bool IsTrackAvailable(Track track) =>
        Profiles.TryGetValue(track, out var profile) && profile.IsAvailable;

    public static TrackProfile ForRace(Track track) =>
        Profiles.TryGetValue(track, out var profile) && profile.IsAvailable ? profile : Suburbs;

    // У доступной трассы должна быть своя геометрия. Для остальных ForRace выбирает профиль Пригорода.
    internal virtual TrackLayout CreateLayout(Track track, int trackPieces) =>
        throw new InvalidOperationException($"Для трассы {Id} не задана геометрия заезда.");
}

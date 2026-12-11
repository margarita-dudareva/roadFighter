using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

internal sealed class MountainTrackProfile : TrackProfile
{
    public override Track Id => Track.Mountain;
    public override TrackAppearance Appearance => new() { Theme = "mountain" };
}

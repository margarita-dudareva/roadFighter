using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

internal sealed class BeachTrackProfile : TrackProfile
{
    public override Track Id => Track.Beach;
    public override TrackAppearance Appearance => new() { Theme = "beach" };
}

using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

internal sealed class BridgeTrackProfile : TrackProfile
{
    public override Track Id => Track.Bridge;
    public override TrackAppearance Appearance => new() { Theme = "bridge" };
}

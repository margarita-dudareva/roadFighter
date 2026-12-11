using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Game;

internal sealed class CountrysideTrackProfile : TrackProfile
{
    public override Track Id => Track.Countryside;
    public override TrackAppearance Appearance => new() { Theme = "countryside" };
}

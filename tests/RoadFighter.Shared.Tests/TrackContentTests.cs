using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Shared.Tests;

/// <summary>Содержимое трасс: картинки совпадают с TrackLayout, лесные сайгаки и мёд, трактор в погоне.</summary>
public class TrackContentTests
{
    public static TheoryData<Track> AllTracks() => [.. Tracks.All];

    [Theory]
    [MemberData(nameof(AllTracks))]
    public void Appearance_HasOneTexturePerTrafficSpriteAndObstacle(Track track)
    {
        // клиент падает при загрузке трассы, если числа не совпадают, — ловим это тестом, а не на защите
        var layout = TrackLayout.For(track);
        var appearance = TrackProfile.ForRace(track).Appearance;
        Assert.Equal(layout.TrafficSprites.Count, appearance.TrafficTextures.Length);
        Assert.Equal(layout.Obstacles.Count, appearance.ObstacleTextures.Length);
        Assert.Equal(layout.HasWolfChase, appearance.WolfFrames.Length > 0);
    }

    [Fact]
    public void Forest_SaigasCrossTheRoad_AndCostPointsAndCoins()
    {
        var layout = TrackLayout.For(Track.Forest);
        var saiga = Assert.Single(layout.Obstacles, o => o.CrossingSpeed > 0);
        Assert.Equal(100, saiga.ScorePenalty);
        Assert.Equal(RaceRules.CoinPenalty, saiga.CoinPenalty);
        Assert.False(saiga.SpinsCar);
        Assert.All(saiga.Placements, placement =>
        {
            // бегут с обочины на обочину через всю дорогу
            Assert.NotNull(placement.EndX);
            Assert.True(Math.Min(placement.StartX, placement.EndX!.Value) < layout.RoadLeft);
            Assert.True(Math.Max(placement.StartX, placement.EndX!.Value) > layout.RoadRight);
        });

        var kind = layout.Obstacles.ToList().IndexOf(saiga);
        Assert.Contains(new RaceWorld(layout, seed: 3).Obstacles, o => o.Kind == kind);
    }

    [Fact]
    public void Forest_HasHoneyPuddles_AndFourKindsOfTraffic()
    {
        var layout = TrackLayout.For(Track.Forest);
        var appearance = TrackProfile.ForRace(Track.Forest).Appearance;
        Assert.Contains("honey", appearance.MudTexture);
        Assert.Null(appearance.MudTheme); // мёд — свой, из папки леса

        var patches = new List<MudPatch>();
        new RaceWorld(layout, seed: 3).Mud.Collect(patches, 0, layout.FinishDistance);
        Assert.NotEmpty(patches);
        Assert.Equal(4, layout.TrafficSprites.Count);
    }

    [Fact]
    public void Countryside_ChaseHasStalledTractors_ThatOnlySlowTheCarDown()
    {
        var layout = TrackLayout.For(Track.Countryside);
        var tractor = layout.Obstacles.Count - 1;
        var definition = layout.Obstacles[tractor];
        Assert.False(definition.SpinsCar);
        Assert.Equal(0, definition.CrossingSpeed);
        Assert.Contains("tractor", TrackProfile.ForRace(Track.Countryside).Appearance.ObstacleTextures[tractor]);

        var course = new WolfChaseCourse(layout, seed: 1);
        Assert.Contains(Enumerable.Range(0, 60), index => course.GetObstacle(index).Kind == tractor);
    }
}

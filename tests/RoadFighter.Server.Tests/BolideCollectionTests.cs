using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Games;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

/// <summary>Пойманный болид: приз, болид трассы в коллекцию, ачивка за все шесть.</summary>
public class BolideCollectionTests
{
    [Fact]
    public async Task CaughtBolides_GoToCollectionOnce_AndAllSixGiveAchievement()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var recorder = server.Services.GetRequiredService<IRaceResultsRecorder>();
        var caught = new RaceDrivingStats(TrafficHits: 1, Skids: 1, LongestCleanDrivingTicks: 0, BolideCaught: true);
        RaceStanding[] standing = [new(alice.UserId, "Alice", 1, 0, Finished: false, RaceTimeMs: 0, caught)];

        // дважды на одной трассе: в коллекции один болид, приз — за каждый заезд
        foreach (var track in new[] { Track.Suburbs, Track.Suburbs })
        {
            var entry = Assert.Single(await recorder.RecordAsync(1, track, standing, CancellationToken.None));
            Assert.Equal((true, RaceRules.BolidePrizeCoins), (entry.BolideCaught, entry.CoinsEarned));
            await recorder.GrantAchievementsAsync(standing, CancellationToken.None);
        }

        var profile = await ProfileAsync(alice);
        Assert.Equal([Track.Suburbs], BolideCollection.Collected(profile.Inventory));
        Assert.DoesNotContain(profile.Achievements, a => a.Code == AchievementCodes.AllBolides);

        foreach (var track in BolideCollection.Tracks.Where(t => t != Track.Suburbs))
        {
            await recorder.RecordAsync(1, track, standing, CancellationToken.None);
            await recorder.GrantAchievementsAsync(standing, CancellationToken.None);
        }

        profile = await ProfileAsync(alice);
        Assert.Equal(BolideCollection.Total, BolideCollection.Collected(profile.Inventory).Count);
        Assert.Contains(profile.Achievements, a => a.Code == AchievementCodes.AllBolides);
    }

    private static async Task<ProfileMessage> ProfileAsync(TestClient client)
    {
        await client.SendAsync(new GetProfileMessage(client.Token));
        return await client.WaitForAsync<ProfileMessage>();
    }
}

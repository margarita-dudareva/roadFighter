using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Data;
using RoadFighter.Server.Games;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

public class RaceAchievementTests
{
    [Fact]
    public async Task AwardsCoinsForEachDistinctUnlockOnlyOnce()
    {
        await using var server = await TestServer.StartAsync();
        using var player = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var achievements = server.Services.GetRequiredService<AchievementRepository>();
        var friendUnlocks = Enumerable.Range(0, 4)
            .Select(_ => achievements.UnlockAsync(player.UserId, AchievementCodes.FirstFriend, CancellationToken.None));

        var unlocks = await Task.WhenAll(friendUnlocks.Append(
            achievements.UnlockAsync(player.UserId, AchievementCodes.NoSkids, CancellationToken.None)));

        Assert.Single(unlocks, unlock => unlock?.Code == AchievementCodes.FirstFriend);
        Assert.Single(unlocks, unlock => unlock?.Code == AchievementCodes.NoSkids);
        Assert.Null(await achievements.UnlockAsync(player.UserId, AchievementCodes.FirstFriend, CancellationToken.None));

        await player.SendAsync(new GetProfileMessage(player.Token));
        var profile = await player.WaitForAsync<ProfileMessage>();
        Assert.Equal(2, profile.Achievements.Count);
        Assert.Equal(6500, profile.Coins);
    }

    [Fact]
    public async Task AwardsCleanDrivingMilestonesAndCountsDistinctTrackFinishes()
    {
        await using var server = await TestServer.StartAsync();
        using var player = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var recorder = server.Services.GetRequiredService<IRaceResultsRecorder>();
        var milestones = AchievementCodes.CleanDrivingMilestones.Select(item => item.Code).ToArray();
        var cleanDriving = new RaceDrivingStats(TrafficHits: 0, Skids: 0, LongestCleanDrivingTicks: 60 * RaceRules.TickRate - 1);
        RaceStanding[] unfinished = [new(player.UserId, "Alice", 1, 0, Finished: false, RaceTimeMs: 0, cleanDriving)];
        await recorder.RecordAsync(1, Track.Countryside, unfinished, CancellationToken.None);
        await recorder.GrantAchievementsAsync(unfinished, CancellationToken.None);
        Assert.Equal(milestones[..2].Order(), (await GetCodesAsync()).Order());

        RaceStanding[] finished =
        [
            unfinished[0] with { Finished = true, RaceTimeMs = 95_000, Score = 2_000,
                Driving = cleanDriving with { LongestCleanDrivingTicks = 90 * RaceRules.TickRate } },
        ];
        foreach (var track in Tracks.All.Where(track => track != Track.Countryside).Append(Track.Suburbs))
            await recorder.RecordAsync(1, track, finished, CancellationToken.None);
        await recorder.GrantAchievementsAsync(finished, CancellationToken.None);
        var afterFiveTracks = await GetCodesAsync();
        Assert.All(milestones, code => Assert.Contains(code, afterFiveTracks));
        Assert.Contains(AchievementCodes.NoTrafficHits, afterFiveTracks);
        Assert.Contains(AchievementCodes.NoSkids, afterFiveTracks);
        Assert.DoesNotContain(AchievementCodes.AllTracksFinished, afterFiveTracks);

        await recorder.RecordAsync(1, Track.Countryside, finished, CancellationToken.None);
        await recorder.GrantAchievementsAsync(finished, CancellationToken.None);
        Assert.Contains(AchievementCodes.AllTracksFinished, await GetCodesAsync());

        async Task<string[]> GetCodesAsync()
        {
            await player.SendAsync(new GetProfileMessage(player.Token));
            var profile = await player.WaitForAsync<ProfileMessage>();
            return profile.Achievements.Select(achievement => achievement.Code).ToArray();
        }
    }
}

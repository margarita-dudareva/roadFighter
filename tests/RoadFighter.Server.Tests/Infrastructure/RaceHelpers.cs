using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Data;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests.Infrastructure;

internal static class RaceHelpers
{
    /// <summary>Заезд на тестовой трассе длится пару секунд; с запасом на медленную машину.</summary>
    public static readonly TimeSpan RaceTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Ждёт снапшот, в котором машина этого клиента уже пересекла финиш (так решил сервер).</summary>
    public static Task<RaceSnapshotMessage> WaitUntilFinishedAsync(TestClient client) =>
        client.WaitForAsync<RaceSnapshotMessage>(
            s => s.Racers.Any(r => r.UserId == client.UserId && r.State.Finished),
            RaceTimeout);

    /// <summary>Записывает игроку финиши на трассах (по умолчанию — на всех, кроме «Сельской местности», и она открывается).</summary>
    public static async Task FinishTracksAsync(TestServer server, TestClient client, params Track[] tracks)
    {
        if (tracks.Length == 0)
            tracks = Tracks.All.Where(t => t != Track.Countryside).ToArray();

        var scores = server.Services.GetRequiredService<ScoreRepository>();
        await scores.SaveRaceAsync(
            tracks.Select(t => new RaceRecord(client.UserId, 100, 1, 1, Finished: true, 0, t, 30_000)).ToList(),
            CancellationToken.None);
    }

    /// <summary>
    /// Профиль, в котором монеты сошлись с <paramref name="baseCoins"/> плюс наградами за полученные ачивки.
    /// Ачивки за заезд сервер выдаёт уже после итогов, поэтому сразу после итогов профиль может быть «на полпути».
    /// </summary>
    public static async Task<ProfileMessage> SettledProfileAsync(TestClient client, int baseCoins)
    {
        ProfileMessage profile;
        var attempt = 0;
        do
        {
            if (attempt++ > 0)
                await Task.Delay(100);
            await client.SendAsync(new GetProfileMessage(client.Token));
            profile = await client.WaitForAsync<ProfileMessage>();
        }
        while (profile.Coins != baseCoins + profile.Achievements.Count * AchievementCodes.RewardCoins && attempt < 30);

        Assert.Equal(baseCoins + profile.Achievements.Count * AchievementCodes.RewardCoins, profile.Coins);
        return profile;
    }

    public static Task<RaceResultsMessage> WaitForResultsAsync(TestClient client) =>
        client.WaitForAsync<RaceResultsMessage>(timeout: RaceTimeout);
}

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

    public static Task<RaceResultsMessage> WaitForResultsAsync(TestClient client) =>
        client.WaitForAsync<RaceResultsMessage>(timeout: RaceTimeout);
}

using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Games;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

/// <summary>Сервер ведёт несколько игр сразу: 4 комнаты, 8 клиентов, в половине комнат соперник обрывает связь.</summary>
public class MultiRoomStressTests
{
    private const int Rooms = 4;

    [Fact]
    public async Task FourRoomsRaceInParallel_DroppedClientsDoNotBreakOtherRoomsOrServer()
    {
        await using var server = await TestServer.StartAsync();
        var games = server.Services.GetRequiredService<GameManager>();
        var hosts = new List<TestClient>();
        var guests = new List<TestClient>();
        var drivers = new List<IAsyncDisposable>();
        try
        {
            for (var i = 0; i < Rooms; i++)
            {
                hosts.Add(await TestClient.ConnectAndRegisterAsync(server, $"Host{i}"));
                guests.Add(await TestClient.ConnectAndRegisterAsync(server, $"Guest{i}"));
            }

            for (var i = 0; i < Rooms; i++)
            {
                await hosts[i].SendAsync(new CreateRoomMessage(hosts[i].Token, $"room{i}", 2, false));
                var room = (await hosts[i].WaitForAsync<RoomStateMessage>()).Room;
                await guests[i].SendAsync(new JoinRoomMessage(guests[i].Token, room.RoomId));
                await hosts[i].WaitForAsync<RoomStateMessage>(s => s.Players.Count == 2);
            }

            Assert.Equal(Rooms, games.RoomCount);

            // Все комнаты стартуют одновременно, все 8 клиентов едут.
            await Task.WhenAll(hosts.Select(h => h.SendAsync(new StartGameMessage(h.Token)).AsTask()));
            await Task.WhenAll(hosts.Concat(guests).Select(c => c.WaitForAsync<RaceStartedMessage>()));
            drivers.AddRange(hosts.Concat(guests).Select(c => c.StartDriving()));

            // В двух комнатах гость посреди заезда обрывает соединение (без Disconnect, как при сбое сети).
            await Task.Delay(300);
            guests[0].Connection.Abort();
            guests[2].Connection.Abort();

            var results = await Task.WhenAll(hosts.Select(RaceHelpers.WaitForResultsAsync));
            for (var i = 0; i < Rooms; i++)
            {
                var expected = i is 0 or 2 ? new[] { $"Host{i}" } : [$"Guest{i}", $"Host{i}"];
                Assert.Equal(expected.Order(), results[i].Results.Select(r => r.Login).Order());
                Assert.All(results[i].Results, r => Assert.True(r.Finished));
            }

            // Сервер жив: принимает новых клиентов, а комнаты оборванных гостей остались у хостов.
            using var late = await TestClient.ConnectAndRegisterAsync(server, "Late");
            await late.SendAsync(new ListRoomsMessage(late.Token));
            Assert.Equal(Rooms, (await late.WaitForAsync<RoomListMessage>()).Rooms.Count);
        }
        finally
        {
            foreach (var driver in drivers)
            {
                await driver.DisposeAsync();
            }

            hosts.Concat(guests).ToList().ForEach(c => c.Dispose());
        }
    }
}

using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Data;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

public class SkinShopTests
{
    [Fact]
    public async Task Purchase_PersistsSelectionAndSendsItAtRaceStart()
    {
        await using var server = await TestServer.StartAsync();
        using var player = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        await player.SendAsync(new SelectSkinMessage(player.Token, 16));
        Assert.False((await player.WaitForAsync<SkinSelectionResultMessage>()).Success);
        await player.SendAsync(new SelectSkinMessage(player.Token, 15));
        Assert.False((await player.WaitForAsync<SkinSelectionResultMessage>()).Success);
        var denied = await player.WaitForAsync<ProfileMessage>();
        Assert.Equal(500, denied.Coins);
        Assert.Equal(CarSkins.Starter, CarSkins.EquippedNumber(denied.Inventory));
        Assert.DoesNotContain(denied.Inventory, item => item.Code == CarSkins.CodeFor(15));

        var scores = server.Services.GetRequiredService<ScoreRepository>();
        await scores.SaveRaceAsync([new RaceRecord(player.UserId, 0, 1, 1, false, 1500, Track.Suburbs, 0)], CancellationToken.None);

        await SelectAsync(player, 15);
        await SelectAsync(player, 1);
        await SelectAsync(player, 15);

        await player.SendAsync(new LogoutMessage(player.Token));
        await player.WaitForAsync<AckMessage>();
        await player.LoginAsync("Alice");
        await player.SendAsync(new GetProfileMessage(player.Token));
        var saved = await player.WaitForAsync<ProfileMessage>();
        Assert.Equal(1000, saved.Coins);
        Assert.Equal((byte)15, CarSkins.EquippedNumber(saved.Inventory));
        Assert.Single(saved.Inventory, item => item.Type == ItemType.Skin && item.Equipped);

        await player.SendAsync(new CreateRoomMessage(player.Token, "Test", 2, IsPrivate: true));
        await player.WaitForAsync<RoomStateMessage>();
        await player.SendAsync(new StartGameMessage(player.Token));
        var race = await player.WaitForAsync<RaceStartedMessage>();
        Assert.Equal((byte)15, Assert.Single(race.Participants, participant => !participant.IsBot).SkinNumber);
        Assert.Equal(CarSkins.Starter, Assert.Single(race.Participants, participant => participant.IsBot).SkinNumber);
    }

    [Fact]
    public async Task ConcurrentSelectionsOfSameSkin_ChargeOnce()
    {
        await using var server = await TestServer.StartAsync();
        using var player = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var scores = server.Services.GetRequiredService<ScoreRepository>();
        await scores.SaveRaceAsync([new RaceRecord(player.UserId, 0, 1, 1, false, 500, Track.Suburbs, 0)], CancellationToken.None);

        var inventory = server.Services.GetRequiredService<InventoryRepository>();
        var selections = await Task.WhenAll(
            inventory.SelectSkinAsync(player.UserId, 2, CancellationToken.None),
            inventory.SelectSkinAsync(player.UserId, 2, CancellationToken.None));

        Assert.All(selections, success => Assert.True(success));
        var items = await inventory.ListAsync(player.UserId, CancellationToken.None);
        Assert.Equal(0, Assert.Single(items, item => item.Type == ItemType.Coins).Quantity);
        Assert.Single(items, item => item.Type == ItemType.Skin && item.Equipped && item.Code == CarSkins.CodeFor(2));
    }

    private static async Task SelectAsync(TestClient player, byte number)
    {
        await player.SendAsync(new SelectSkinMessage(player.Token, number));
        var profile = await player.WaitForAsync<ProfileMessage>();
        var result = await player.WaitForAsync<SkinSelectionResultMessage>();
        Assert.True(result.Success);
        Assert.Equal(number, result.SkinNumber);
        Assert.Equal(1000, profile.Coins);
        Assert.Equal(number, CarSkins.EquippedNumber(profile.Inventory));
    }
}

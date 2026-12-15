using Microsoft.Extensions.DependencyInjection;
using RoadFighter.Server.Data;
using RoadFighter.Server.Tests.Infrastructure;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Tests;

/// <summary>Магазин улучшений: сервер проверяет цену и уровень, улучшения меняют машину в заезде.</summary>
public class UpgradeShopTests
{
    [Fact]
    public async Task Upgrades_CostCoins_RaiseLevel_AndStopAtMaximum()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");

        // 500 стартовых монет меньше цены первого уровня (800)
        var refused = await BuyAsync(alice, UpgradeKind.MaxSpeed);
        Assert.Equal((false, (byte)0), (refused.Success, refused.Level));

        await GiveCoinsAsync(server, alice, 20_000);
        var coins = await CoinsAsync(alice);
        for (byte level = 1; level <= CarUpgrades.MaxLevel; level++)
        {
            var bought = await BuyAsync(alice, UpgradeKind.MaxSpeed);
            Assert.Equal((true, level), (bought.Success, bought.Level));
            coins -= CarUpgrades.PriceFor(level);
            Assert.Equal(coins, await CoinsAsync(alice));
        }

        var atMax = await BuyAsync(alice, UpgradeKind.MaxSpeed);
        Assert.Equal((false, CarUpgrades.MaxLevel), (atMax.Success, atMax.Level));
        Assert.Equal(coins, await CoinsAsync(alice));

        await alice.SendAsync(new GetProfileMessage(alice.Token));
        var levels = CarUpgrades.LevelsFrom((await alice.WaitForAsync<ProfileMessage>()).Inventory);
        Assert.Equal(new UpgradeLevels(CarUpgrades.MaxLevel, 0, 0), levels);
    }

    [Fact]
    public async Task BoughtUpgrades_ChangeTheCarInRace()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        await GiveCoinsAsync(server, alice, 10_000);
        await BuyAsync(alice, UpgradeKind.MaxSpeed);
        await BuyAsync(alice, UpgradeKind.Acceleration);
        await BuyAsync(alice, UpgradeKind.Acceleration);
        await BuyAsync(alice, UpgradeKind.Handling);

        await alice.SendAsync(new CreateRoomMessage(alice.Token, "solo", 2, IsPrivate: true));
        await alice.WaitForAsync<RoomStateMessage>();
        await alice.SendAsync(new StartGameMessage(alice.Token));
        var started = await alice.WaitForAsync<RaceStartedMessage>();

        var me = started.Participants.Single(p => p.UserId == alice.UserId);
        var expected = CarUpgrades.Apply(CarStats.Base, new UpgradeLevels(1, 2, 1));
        Assert.Equal(expected, me.Stats);
        Assert.True(me.MaxSpeed > CarStats.Base.MaxSpeed);
    }

    [Fact]
    public async Task ConcurrentPurchases_ChargeEachLevelOnce()
    {
        await using var server = await TestServer.StartAsync();
        using var alice = await TestClient.ConnectAndRegisterAsync(server, "Alice");
        var inventory = server.Services.GetRequiredService<InventoryRepository>();
        await GiveCoinsAsync(server, alice, 100_000);
        var before = await CoinsAsync(alice);

        // десять одновременных покупок: купятся ровно три уровня, остальные упрутся в максимум
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => inventory.BuyUpgradeAsync(alice.UserId, UpgradeKind.Handling, CancellationToken.None)));

        Assert.Equal(3, outcomes.Count(o => o.Outcome == UpgradePurchase.Bought));
        Assert.Equal(before - Enumerable.Range(1, 3).Sum(l => CarUpgrades.PriceFor((byte)l)), await CoinsAsync(alice));
    }

    private static async Task<UpgradeResultMessage> BuyAsync(TestClient client, UpgradeKind kind)
    {
        await client.SendAsync(new BuyUpgradeMessage(client.Token, kind));
        return await client.WaitForAsync<UpgradeResultMessage>();
    }

    private static async Task<int> CoinsAsync(TestClient client)
    {
        await client.SendAsync(new GetProfileMessage(client.Token));
        return (await client.WaitForAsync<ProfileMessage>()).Coins;
    }

    /// <summary>Монеты на счёт — через сохранение заезда (так их и получают в игре).</summary>
    private static async Task GiveCoinsAsync(TestServer server, TestClient client, int amount)
    {
        var scores = server.Services.GetRequiredService<ScoreRepository>();
        await scores.SaveRaceAsync(
            [new RaceRecord(client.UserId, 0, 1, 1, Finished: false, amount, Track.Suburbs, 0)], CancellationToken.None);
    }
}

using Npgsql;
using RoadFighter.Shared.Game;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Data;

/// <summary>
/// Чем закончилась покупка улучшения.
/// </summary>
internal enum UpgradePurchase { Bought, MaxLevel, NotEnoughCoins }

/// <summary>
/// Таблица inventory: монеты, скины, улучшения и пойманные болиды. Каждая покупка — одна транзакция, в которой
/// строка игрока в users блокируется (<c>SELECT … FOR NO KEY UPDATE</c>): два одновременных запроса не потратят одни и те же монеты.
/// </summary>
internal sealed class InventoryRepository(NpgsqlDataSource dataSource)
{
    /// <summary>Покупка и выбор скина происходят в одной транзакции. Уже купленный скин выбирается бесплатно.</summary>
    public async Task<bool> SelectSkinAsync(long userId, byte number, CancellationToken cancellationToken)
    {
        var code = CarSkins.CodeFor(number);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await LockPlayerAsync(connection, transaction, userId, cancellationToken);

        await using var owned = new NpgsqlCommand(
            "SELECT 1 FROM inventory WHERE user_id = @id AND item_type = @type AND item_code = @code AND quantity > 0",
            connection, transaction);
        owned.Parameters.AddWithValue("id", userId);
        owned.Parameters.AddWithValue("type", (short)ItemType.Skin);
        owned.Parameters.AddWithValue("code", code);
        if (number != CarSkins.Starter && await owned.ExecuteScalarAsync(cancellationToken) is null
            && !await TryDebitCoinsAsync(connection, transaction, userId, CarSkins.Price, cancellationToken))
            return false;

        await using var equip = new NpgsqlCommand(
            """
            UPDATE inventory SET equipped = FALSE WHERE user_id = @id AND item_type = @type AND equipped AND item_code <> @code;
            INSERT INTO inventory (user_id, item_type, item_code, quantity, equipped)
            VALUES (@id, @type, @code, 1, TRUE)
            ON CONFLICT (user_id, item_type, item_code)
            DO UPDATE SET equipped = TRUE, quantity = GREATEST(inventory.quantity, 1)
            """, connection, transaction);
        equip.Parameters.AddWithValue("id", userId);
        equip.Parameters.AddWithValue("type", (short)ItemType.Skin);
        equip.Parameters.AddWithValue("code", code);
        await equip.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Покупка следующего уровня улучшения одной транзакцией: списание цены уровня и запись нового уровня
    /// (уровень хранится в количестве предмета). Возвращает итог и уровень после покупки.
    /// </summary>
    public async Task<(UpgradePurchase Outcome, byte Level)> BuyUpgradeAsync(long userId, UpgradeKind kind, CancellationToken cancellationToken)
    {
        var code = CarUpgrades.CodeFor(kind);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await LockPlayerAsync(connection, transaction, userId, cancellationToken);

        await using var current = new NpgsqlCommand(
            "SELECT quantity FROM inventory WHERE user_id = @id AND item_type = @type AND item_code = @code", connection, transaction);
        current.Parameters.AddWithValue("id", userId);
        current.Parameters.AddWithValue("type", (short)ItemType.Upgrade);
        current.Parameters.AddWithValue("code", code);
        var level = (byte)Math.Clamp(await current.ExecuteScalarAsync(cancellationToken) as int? ?? 0, 0, CarUpgrades.MaxLevel);
        if (level >= CarUpgrades.MaxLevel)
            return (UpgradePurchase.MaxLevel, level);

        var next = (byte)(level + 1);
        if (!await TryDebitCoinsAsync(connection, transaction, userId, CarUpgrades.PriceFor(next), cancellationToken))
            return (UpgradePurchase.NotEnoughCoins, level);

        await using var raise = new NpgsqlCommand(
            """
            INSERT INTO inventory (user_id, item_type, item_code, quantity) VALUES (@id, @type, @code, @level)
            ON CONFLICT (user_id, item_type, item_code) DO UPDATE SET quantity = EXCLUDED.quantity
            """, connection, transaction);
        raise.Parameters.AddWithValue("id", userId);
        raise.Parameters.AddWithValue("type", (short)ItemType.Upgrade);
        raise.Parameters.AddWithValue("code", code);
        raise.Parameters.AddWithValue("level", (int)next);
        await raise.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (UpgradePurchase.Bought, next);
    }

    /// <summary>Добавляет болид трассы в коллекцию игрока (если его там ещё нет).</summary>
    public async Task AddBolideAsync(long userId, Track track, CancellationToken cancellationToken)
    {
        if (!BolideCollection.Tracks.Contains(track))
            return;

        await using var command = dataSource.CreateCommand(
            """
            INSERT INTO inventory (user_id, item_type, item_code, quantity) VALUES (@id, @type, @code, 1)
            ON CONFLICT (user_id, item_type, item_code) DO NOTHING
            """);
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("type", (short)ItemType.Car);
        command.Parameters.AddWithValue("code", BolideCollection.CodeFor(track));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Сколько разных болидов в коллекции игрока.</summary>
    public async Task<int> CountBolidesAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT COUNT(*) FROM inventory WHERE user_id = @id AND item_type = @type AND item_code LIKE @prefix AND quantity > 0");
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("type", (short)ItemType.Car);
        command.Parameters.AddWithValue("prefix", BolideCollection.CodePrefix + "%");
        return (int)(long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    public async Task<IReadOnlyList<InventoryItemInfo>> ListAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT item_type, item_code, quantity, equipped
            FROM inventory
            WHERE user_id = @id
            ORDER BY item_type, item_code
            """);
        command.Parameters.AddWithValue("id", userId);

        var result = new List<InventoryItemInfo>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new InventoryItemInfo(
                (ItemType)reader.GetInt16(0),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetBoolean(3)));
        }

        return result;
    }

    /// <summary>Покупки одного игрока выполняются по очереди, даже если пришли с разных соединений.</summary>
    private static async Task LockPlayerAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, long userId,
        CancellationToken cancellationToken)
    {
        await using var playerLock = new NpgsqlCommand("SELECT id FROM users WHERE id = @id FOR NO KEY UPDATE", connection, transaction);
        playerLock.Parameters.AddWithValue("id", userId);
        await playerLock.ExecuteScalarAsync(cancellationToken);
    }

    /// <summary>Списывает монеты, только если их хватает. <c>false</c> — монет мало, баланс не изменился.</summary>
    private static async Task<bool> TryDebitCoinsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, long userId,
        int price, CancellationToken cancellationToken)
    {
        await using var debit = new NpgsqlCommand(
            """
            UPDATE inventory SET quantity = quantity - @price
            WHERE user_id = @id AND item_type = @type AND item_code = @code AND quantity >= @price
            """, connection, transaction);
        debit.Parameters.AddWithValue("id", userId);
        debit.Parameters.AddWithValue("type", (short)ItemType.Coins);
        debit.Parameters.AddWithValue("code", ItemCodes.Coins);
        debit.Parameters.AddWithValue("price", price);
        return await debit.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}

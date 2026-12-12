using Npgsql;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Data;

internal sealed class InventoryRepository(NpgsqlDataSource dataSource)
{
    public async Task<byte> GetEquippedSkinAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT item_code FROM inventory WHERE user_id = @id AND item_type = @type AND equipped AND quantity > 0 LIMIT 1");
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("type", (short)ItemType.Skin);
        var code = await command.ExecuteScalarAsync(cancellationToken) as string;
        return CarSkins.OrStarter(CarSkins.NumberFor(code));
    }

    /// <summary>Покупка и выбор скина происходят в одной транзакции. Уже купленный скин выбирается бесплатно.</summary>
    public async Task<bool> SelectSkinAsync(long userId, byte number, CancellationToken cancellationToken)
    {
        var code = CarSkins.CodeFor(number);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Запросы выбора для одного игрока выполняются по очереди, даже если пришли с разных соединений.
        await using var playerLock = new NpgsqlCommand("SELECT id FROM users WHERE id = @id FOR NO KEY UPDATE", connection, transaction);
        playerLock.Parameters.AddWithValue("id", userId);
        await playerLock.ExecuteScalarAsync(cancellationToken);

        await using var owned = new NpgsqlCommand(
            "SELECT 1 FROM inventory WHERE user_id = @id AND item_type = @type AND item_code = @code AND quantity > 0",
            connection, transaction);
        owned.Parameters.AddWithValue("id", userId);
        owned.Parameters.AddWithValue("type", (short)ItemType.Skin);
        owned.Parameters.AddWithValue("code", code);
        if (number != CarSkins.Starter && await owned.ExecuteScalarAsync(cancellationToken) is null)
        {
            await using var debit = new NpgsqlCommand(
                """
                UPDATE inventory SET quantity = quantity - @price
                WHERE user_id = @id AND item_type = @type AND item_code = @code AND quantity >= @price
                """, connection, transaction);
            debit.Parameters.AddWithValue("id", userId);
            debit.Parameters.AddWithValue("type", (short)ItemType.Coins);
            debit.Parameters.AddWithValue("code", ItemCodes.Coins);
            debit.Parameters.AddWithValue("price", CarSkins.Price);
            if (await debit.ExecuteNonQueryAsync(cancellationToken) == 0)
                return false;
        }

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
}

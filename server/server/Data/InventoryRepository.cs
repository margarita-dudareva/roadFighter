using Npgsql;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Data;

internal sealed class InventoryRepository(NpgsqlDataSource dataSource)
{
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

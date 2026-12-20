using Npgsql;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Data;

/// <summary>Итог гонки для одного игрока, который нужно сохранить.</summary>
internal sealed record RaceRecord(long UserId, int Score, int Place, int Players, bool Finished, int CoinsEarned, Track Track, int RaceTimeMs);

internal sealed record TopScoreRecord(long UserId, byte[] LoginEncrypted, int Score, DateTime AchievedAt);

internal sealed record TrackRecord(Track Track, long UserId, byte[] LoginEncrypted, int RaceTimeMs, DateTime AchievedAt);

internal sealed record PlayerStats(int BestScore, int RacesPlayed, int Wins);

/// <summary>
/// Таблица scores: результат каждого заезда (очки, место, время, трасса). Отсюда берутся top-scores, топ-10 по трассам,
/// статистика профиля и список пройденных трасс для замка «Сельской местности».
/// </summary>
internal sealed class ScoreRepository(NpgsqlDataSource dataSource)
{
    /// <summary>Сохраняет результаты гонки и начисляет монеты — одной транзакцией.</summary>
    public async Task SaveRaceAsync(IReadOnlyCollection<RaceRecord> records, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var batch = new NpgsqlBatch(connection, transaction);

        foreach (var record in records)
        {
            if (record.Finished)
            {
                var insertScore = new NpgsqlBatchCommand(
                    "INSERT INTO scores (user_id, score, place, players, track, race_time_ms) VALUES ($1, $2, $3, $4, $5, $6)");
                insertScore.Parameters.AddWithValue(record.UserId);
                insertScore.Parameters.AddWithValue(record.Score);
                insertScore.Parameters.AddWithValue((short)record.Place);
                insertScore.Parameters.AddWithValue((short)record.Players);
                insertScore.Parameters.AddWithValue((short)record.Track);
                insertScore.Parameters.AddWithValue(record.RaceTimeMs);
                batch.BatchCommands.Add(insertScore);
            }

            if (record.CoinsEarned > 0)
            {
                var addCoins = new NpgsqlBatchCommand(
                    """
                    INSERT INTO inventory (user_id, item_type, item_code, quantity)
                    VALUES ($1, $2, $3, $4)
                    ON CONFLICT (user_id, item_type, item_code)
                    DO UPDATE SET quantity = inventory.quantity + EXCLUDED.quantity
                    """);
                addCoins.Parameters.AddWithValue(record.UserId);
                addCoins.Parameters.AddWithValue((short)ItemType.Coins);
                addCoins.Parameters.AddWithValue(ItemCodes.Coins);
                addCoins.Parameters.AddWithValue(record.CoinsEarned);
                batch.BatchCommands.Add(addCoins);
            }
        }

        if (batch.BatchCommands.Count > 0)
        {
            await batch.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Топ игроков по лучшему результату (по одной строке на игрока).</summary>
    public async Task<IReadOnlyList<TopScoreRecord>> GetTopAsync(int count, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT best.user_id, u.login_encrypted, best.score, best.achieved_at
            FROM (
                SELECT DISTINCT ON (user_id) user_id, score, achieved_at
                FROM scores
                ORDER BY user_id, score DESC, achieved_at
            ) best
            JOIN users u ON u.id = best.user_id
            ORDER BY best.score DESC, best.achieved_at
            LIMIT @count
            """);
        command.Parameters.AddWithValue("count", count);

        var result = new List<TopScoreRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new TopScoreRecord(
                reader.GetInt64(0),
                reader.GetFieldValue<byte[]>(1),
                reader.GetInt32(2),
                reader.GetDateTime(3)));
        }

        return result;
    }

    /// <summary>Самый быстрый заезд на каждой трассе (при равенстве времени — кто раньше его показал).</summary>
    public async Task<IReadOnlyList<TrackRecord>> GetTrackRecordsAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT best.track, best.user_id, u.login_encrypted, best.race_time_ms, best.achieved_at
            FROM (
                SELECT DISTINCT ON (track) track, user_id, race_time_ms, achieved_at
                FROM scores
                WHERE race_time_ms > 0 AND track BETWEEN @first AND @last
                ORDER BY track, race_time_ms, achieved_at
            ) best
            JOIN users u ON u.id = best.user_id
            ORDER BY best.track
            """);
        command.Parameters.AddWithValue("first", (short)Track.Suburbs);
        command.Parameters.AddWithValue("last", (short)Track.Countryside);

        var result = new List<TrackRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new TrackRecord(
                (Track)reader.GetInt16(0),
                reader.GetInt64(1),
                reader.GetFieldValue<byte[]>(2),
                reader.GetInt32(3),
                reader.GetDateTime(4)));
        }

        return result;
    }

    /// <summary>
    /// Топ трассы: лучшее время каждого игрока на ней, от самого быстрого. При равном времени выше тот,
    /// кто показал его раньше.
    /// </summary>
    public async Task<IReadOnlyList<TrackRecord>> GetTrackTopAsync(Track track, int count, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT best.user_id, u.login_encrypted, best.race_time_ms, best.achieved_at
            FROM (
                SELECT DISTINCT ON (user_id) user_id, race_time_ms, achieved_at
                FROM scores
                WHERE track = @track AND race_time_ms > 0
                ORDER BY user_id, race_time_ms, achieved_at
            ) best
            JOIN users u ON u.id = best.user_id
            ORDER BY best.race_time_ms, best.achieved_at
            LIMIT @count
            """);
        command.Parameters.AddWithValue("track", (short)track);
        command.Parameters.AddWithValue("count", count);

        var result = new List<TrackRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new TrackRecord(
                track,
                reader.GetInt64(0),
                reader.GetFieldValue<byte[]>(1),
                reader.GetInt32(2),
                reader.GetDateTime(3)));
        }

        return result;
    }

    public async Task<PlayerStats> GetStatsAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT COALESCE(MAX(score), 0),
                   COUNT(*),
                   COUNT(*) FILTER (WHERE place = 1 AND players > 1 AND track <> @cooperative_track)
            FROM scores
            WHERE user_id = @id
            """);
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("cooperative_track", (short)Track.Countryside);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new PlayerStats(reader.GetInt32(0), (int)reader.GetInt64(1), (int)reader.GetInt64(2));
    }

    /// <summary>Трассы, на которых игрок хоть раз доехал до финиша (у недоехавших время заезда 0).</summary>
    public async Task<IReadOnlyList<Track>> GetFinishedTracksAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT DISTINCT track FROM scores WHERE user_id = @id AND race_time_ms > 0 ORDER BY track");
        command.Parameters.AddWithValue("id", userId);
        var tracks = new List<Track>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var track = (Track)reader.GetInt16(0);
            if (Tracks.IsValid(track))
                tracks.Add(track);
        }

        return tracks;
    }

    public async Task<bool> HasFinishedAllTracksAsync(long userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            """
            SELECT COUNT(DISTINCT track) = @track_count
            FROM scores
            WHERE user_id = @id AND race_time_ms > 0 AND track BETWEEN @first AND @last
            """);
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("track_count", Tracks.All.Count());
        command.Parameters.AddWithValue("first", (short)Track.Suburbs);
        command.Parameters.AddWithValue("last", (short)Track.Countryside);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}

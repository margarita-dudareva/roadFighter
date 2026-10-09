using RoadFighter.Server.Data;
using RoadFighter.Server.Sessions;
using RoadFighter.Shared.Messages;

namespace RoadFighter.Server.Services;

/// <summary>Выдача достижений с уведомлением игрока, если он онлайн.</summary>
internal sealed class AchievementService(AchievementRepository achievements, PresenceService presence)
{
    public async Task UnlockAsync(long userId, string code, CancellationToken cancellationToken)
    {
        var unlocked = await achievements.UnlockAsync(userId, code, cancellationToken);
        if (unlocked is not null)
        {
            presence.Find(userId)?.Send(new AchievementUnlockedMessage(unlocked));
        }
    }
}

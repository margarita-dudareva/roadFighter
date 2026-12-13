using Microsoft.Extensions.Logging;
using RoadFighter.Shared.Game;

namespace RoadFighter.Server.Games;

/// <summary>Считает столкновения одного серверного заезда и выводит итоговую сводку.</summary>
internal sealed class RaceCollisionLog
{
    internal static readonly EventId SummaryEvent = new(2, "RaceCollisionSummary");

    private sealed class ParticipantTotals(RaceParticipant participant)
    {
        public RaceParticipant Participant { get; } = participant;
        public int Traffic { get; set; }
        public int RoadObstacles { get; set; }
        public int MovingObstacles { get; set; }
    }

    private readonly ILogger _logger;
    private readonly ParticipantTotals[] _totals;

    public RaceCollisionLog(ILogger logger, IReadOnlyList<RaceParticipant> participants)
    {
        _logger = logger;
        _totals = participants.Select(participant => new ParticipantTotals(participant)).ToArray();

        foreach (var totals in _totals)
            totals.Participant.Racer.Collision += collision => Record(totals, collision);
    }

    public void LogSummary()
    {
        foreach (var totals in _totals)
        {
            _logger.LogInformation(SummaryEvent,
                "{Player}: машины потока — {TrafficHits}, препятствия на дороге — {RoadObstacleHits}, движущиеся препятствия — {MovingObstacleHits}.",
                totals.Participant.Login, totals.Traffic, totals.RoadObstacles, totals.MovingObstacles);
        }
    }

    private static void Record(ParticipantTotals totals, RaceCollisionKind kind)
    {
        if (totals.Participant.Left)
            return;

        switch (kind)
        {
            case RaceCollisionKind.Traffic:
                totals.Traffic++;
                break;
            case RaceCollisionKind.RoadObstacle:
                totals.RoadObstacles++;
                break;
            case RaceCollisionKind.MovingObstacle:
                totals.MovingObstacles++;
                break;
        }
    }
}

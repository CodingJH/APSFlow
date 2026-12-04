namespace APSFlow.Engine.Dispatching;

/// <summary>
/// Q-time 우선 규칙 : Q-time 마감이 가장 임박한 Lot부터 처리한다.
/// Q-time 제약이 걸린 Lot이 없으면 먼저 도착한 Lot부터 (FIFO).
/// </summary>
public sealed class QTimeRule : IDispatchRule
{
    public string Name => "QTIME";

    public QueuedLot Select(IReadOnlyList<QueuedLot> queue, DispatchContext context) =>
        queue.OrderBy(q => q.QTimeDeadline ?? TimeSpan.MaxValue)
             .ThenBy(q => q.ArrivalTime)
             .First();
}

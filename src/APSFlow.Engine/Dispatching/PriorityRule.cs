namespace APSFlow.Engine.Dispatching;

/// <summary>
/// 우선순위 규칙 : Priority 값이 큰 Lot(긴급 Lot, Hot Lot)부터 처리한다.
/// 우선순위가 같으면 먼저 도착한 Lot부터 (FIFO).
/// </summary>
public sealed class PriorityRule : IDispatchRule
{
    public string Name => "PRIORITY";

    public QueuedLot Select(IReadOnlyList<QueuedLot> queue, DispatchContext context) =>
        queue.OrderByDescending(q => q.Lot.Priority)
             .ThenBy(q => q.ArrivalTime)
             .First();
}

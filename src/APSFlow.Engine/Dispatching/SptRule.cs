namespace APSFlow.Engine.Dispatching;

/// <summary>
/// SPT (Shortest Processing Time) : 이번 Step의 처리 시간이 가장 짧은 Lot부터 처리한다.
/// 짧은 작업을 먼저 빼서 평균 대기 시간을 줄이는 데 유리하지만, 긴 작업은 오래 밀릴 수 있다.
/// 처리 시간이 같으면 먼저 도착한 Lot부터 (FIFO).
/// </summary>
public sealed class SptRule : IDispatchRule
{
    public string Name => "SPT";

    public QueuedLot Select(IReadOnlyList<QueuedLot> queue, DispatchContext context) =>
        queue.OrderBy(q => q.Lot.CurrentStep!.ProcessTime)
             .ThenBy(q => q.ArrivalTime)
             .First();
}

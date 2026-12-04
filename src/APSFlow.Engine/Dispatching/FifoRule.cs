namespace APSFlow.Engine.Dispatching;

/// <summary>FIFO (First In, First Out) : 대기열에 먼저 들어온 Lot부터 처리한다.</summary>
public sealed class FifoRule : IDispatchRule
{
    public string Name => "FIFO";

    // 도착 시각이 같으면 대기열에 먼저 추가된 Lot (MinBy는 첫 번째 최소값을 돌려준다)
    public QueuedLot Select(IReadOnlyList<QueuedLot> queue, DispatchContext context) => queue.MinBy(q => q.ArrivalTime)!;
}

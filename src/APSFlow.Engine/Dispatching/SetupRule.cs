namespace APSFlow.Engine.Dispatching;

/// <summary>
/// 셋업 최소화 규칙 : 장비의 현재 셋업과 같은 Lot(또는 셋업이 필요 없는 Lot)을 먼저 처리해서
/// 셋업 교체 횟수를 줄인다. 같은 조건이면 먼저 도착한 Lot부터 (FIFO).
/// </summary>
public sealed class SetupRule : IDispatchRule
{
    public string Name => "SETUP";

    public QueuedLot Select(IReadOnlyList<QueuedLot> queue, DispatchContext context) =>
        queue.OrderBy(q => NeedsSetup(q, context) ? 1 : 0)
             .ThenBy(q => q.ArrivalTime)
             .First();

    private static bool NeedsSetup(QueuedLot q, DispatchContext context)
    {
        var key = q.Lot.CurrentStep!.SetupKey;
        return key is not null && key != context.CurrentSetupKey;
    }
}

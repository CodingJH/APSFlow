using APSFlow.Engine.Model;

namespace APSFlow.Engine.Dispatching;

/// <summary>
/// 장비 그룹 대기열에 들어와 있는 Lot과, 대기열에 들어온 시각.
/// QTimeDeadline : 이 Step을 이 시각까지 시작해야 Q-time을 지킬 수 있음 (해당 제약이 없으면 null).
/// </summary>
public sealed record QueuedLot(Lot Lot, TimeSpan ArrivalTime, TimeSpan? QTimeDeadline = null);

/// <summary>
/// 디스패칭 시점의 상황 : 현재 시각, 다음 Lot을 고르려는 장비, 그 장비의 현재 셋업 상태.
/// </summary>
public sealed record DispatchContext(TimeSpan Now, Tool Tool, string? CurrentSetupKey);

/// <summary>
/// 디스패칭 규칙 : 장비가 비었을 때 대기 중인 Lot 중 무엇을 먼저 처리할지 고른다.
/// 새 규칙(우선순위, 최단 처리시간 등)은 이 인터페이스를 구현해 추가한다.
/// </summary>
public interface IDispatchRule
{
    string Name { get; }

    /// <summary>대기열(항상 1개 이상)에서 이 장비가 다음에 처리할 Lot을 고른다.</summary>
    QueuedLot Select(IReadOnlyList<QueuedLot> queue, DispatchContext context);
}

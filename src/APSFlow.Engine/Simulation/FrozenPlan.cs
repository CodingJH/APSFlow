namespace APSFlow.Engine.Simulation;

/// <summary>이전 계획에서 고정할 작업 하나 : 이 Lot의 이 Step은 이 장비에서 (이 순서대로) 처리한다.</summary>
public sealed record FrozenOperation(string LotId, string StepId, string ToolId, TimeSpan Start);

/// <summary>
/// Frozen 구간 (Time Fence) : 재계획할 때 계획 시작부터 Fence까지 시작하기로 했던 작업은 바꾸지 않는다.
/// 이미 자재·인력·레시피가 준비된 가까운 작업을 매번 뒤집으면 현장이 혼란스러워지기 때문이다 (계획 안정성).
///
/// 고정하는 것은 "어느 장비에서, 어떤 순서로"이다. 시각은 고장 같은 변화가 있으면 뒤로 밀릴 수 있다.
/// Fence 밖(이후)의 작업은 새 데이터로 자유롭게 다시 스케줄링한다.
/// </summary>
public sealed class FrozenPlan
{
    public FrozenPlan(TimeSpan fence, IEnumerable<FrozenOperation> operations)
    {
        if (fence < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(fence), "Frozen 구간은 0 이상이어야 합니다.");
        Fence = fence;
        Operations = operations.Where(o => o.Start < fence).OrderBy(o => o.Start).ToList();
    }

    /// <summary>계획 시작부터 이 시간 안에 시작하는 작업을 고정.</summary>
    public TimeSpan Fence { get; }

    /// <summary>고정할 작업 (시작 순).</summary>
    public IReadOnlyList<FrozenOperation> Operations { get; }

    public static FrozenPlan None { get; } = new(TimeSpan.Zero, []);

    /// <summary>이전 계획 결과에서 Fence 안에 시작하는 작업을 고정한다.</summary>
    public static FrozenPlan From(SimulationResult previous, TimeSpan fence) =>
        new(fence, previous.Operations.Select(o => new FrozenOperation(o.LotId, o.StepId, o.ToolId, o.Start)));
}

/// <summary>
/// 두 계획의 차이 (계획 안정성, Nervousness). 이전 계획에 있던 작업(Lot·Step)이 새 계획에서 얼마나 바뀌었는지 센다.
/// Changed = 장비가 바뀌었거나 시작 시각이 <see cref="PlanComparison.ShiftThreshold"/> 이상 움직인 작업.
/// InFence… = 이전 계획에서 Frozen 구간 안에 시작하던 작업만 본 값 (현장이 이미 준비한 작업).
/// </summary>
public sealed record PlanChange(
    int Compared, int ToolChanged, int Shifted, int Changed, TimeSpan AverageShift,
    int InFenceCompared, int InFenceChanged)
{
    /// <summary>바뀐 작업 비율 (0~1).</summary>
    public double ChangeRate => Compared == 0 ? 0 : Changed / (double)Compared;

    public double InFenceChangeRate => InFenceCompared == 0 ? 0 : InFenceChanged / (double)InFenceCompared;
}

public static class PlanComparison
{
    /// <summary>이만큼 이상 시작 시각이 움직이면 "바뀐 작업"으로 본다.</summary>
    public static TimeSpan ShiftThreshold { get; } = TimeSpan.FromMinutes(30);

    public static PlanChange Compare(SimulationResult previous, SimulationResult current, TimeSpan fence) =>
        Compare(previous.Operations.Select(o => new FrozenOperation(o.LotId, o.StepId, o.ToolId, o.Start)).ToList(), current, fence);

    /// <summary>저장된 계획(예 : 확정해 MES로 보낸 계획의 작업 목록)과 새 계획을 비교한다.</summary>
    public static PlanChange Compare(IReadOnlyList<FrozenOperation> previous, SimulationResult current, TimeSpan fence)
    {
        var now = current.Operations.ToDictionary(o => (o.LotId, o.StepId));
        int compared = 0, toolChanged = 0, shifted = 0, changed = 0, inFence = 0, inFenceChanged = 0;
        var shiftSum = TimeSpan.Zero;

        foreach (var p in previous)
        {
            if (!now.TryGetValue((p.LotId, p.StepId), out var c))
                continue;
            compared++;
            var shift = (c.Start - p.Start).Duration();
            shiftSum += shift;
            var tool = c.ToolId != p.ToolId;
            var moved = shift >= ShiftThreshold;
            if (tool) toolChanged++;
            if (moved) shifted++;
            if (tool || moved) changed++;
            if (p.Start < fence)
            {
                inFence++;
                if (tool || moved) inFenceChanged++;
            }
        }

        var avg = compared == 0 ? TimeSpan.Zero : shiftSum / compared;
        return new PlanChange(compared, toolChanged, shifted, changed, avg, inFence, inFenceChanged);
    }
}

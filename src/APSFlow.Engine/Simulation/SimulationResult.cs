namespace APSFlow.Engine.Simulation;

/// <summary>Lot 하나가 장비 하나에서 Step 하나를 처리한 기록 (Gantt 막대 1개에 해당).</summary>
public sealed record OperationRecord(
    string LotId,
    string StepId,
    string ToolGroupId,
    string ToolId,
    TimeSpan QueueEntered,
    TimeSpan Start,
    TimeSpan End)
{
    public TimeSpan WaitTime => Start - QueueEntered;
    public TimeSpan ProcessTime => End - Start;
}

/// <summary>Q-time 제약을 어긴 기록.</summary>
public sealed record QTimeViolation(string LotId, string FromStepId, string ToStepId, TimeSpan Limit, TimeSpan Actual)
{
    /// <summary>제한을 초과한 시간.</summary>
    public TimeSpan Excess => Actual - Limit;
}

/// <summary>Lot 하나의 최종 결과.</summary>
public sealed record LotResult(string LotId, int Priority, TimeSpan ReleaseTime, TimeSpan CompletionTime, TimeSpan TotalWaitTime)
{
    /// <summary>투입부터 완료까지 걸린 시간 (Cycle Time, TAT).</summary>
    public TimeSpan CycleTime => CompletionTime - ReleaseTime;
}

/// <summary>장비 하나의 가동 결과.</summary>
public sealed record ToolResult(string ToolId, string ToolGroupId, TimeSpan BusyTime, double Utilization);

/// <summary>시뮬레이션 전체 결과와 KPI.</summary>
public sealed class SimulationResult
{
    public SimulationResult(string ruleName, IReadOnlyList<OperationRecord> operations,
        IReadOnlyList<LotResult> lots, IEnumerable<(string ToolId, string ToolGroupId)> tools,
        IReadOnlyList<QTimeViolation>? qTimeViolations = null)
    {
        RuleName = ruleName;
        QTimeViolations = qTimeViolations ?? [];
        Operations = operations;
        Lots = lots;
        Makespan = lots.Count == 0 ? TimeSpan.Zero : lots.Max(l => l.CompletionTime);

        Tools = tools.Select(t =>
        {
            var busy = operations.Where(o => o.ToolId == t.ToolId)
                .Aggregate(TimeSpan.Zero, (sum, o) => sum + o.ProcessTime);
            var utilization = Makespan == TimeSpan.Zero ? 0 : busy / Makespan;
            return new ToolResult(t.ToolId, t.ToolGroupId, busy, utilization);
        }).ToList();
    }

    public string RuleName { get; }
    public IReadOnlyList<OperationRecord> Operations { get; }
    public IReadOnlyList<LotResult> Lots { get; }
    public IReadOnlyList<ToolResult> Tools { get; }
    public IReadOnlyList<QTimeViolation> QTimeViolations { get; }

    /// <summary>시뮬레이션 시작부터 마지막 Lot 완료까지 걸린 시간.</summary>
    public TimeSpan Makespan { get; }

    public TimeSpan AverageCycleTime => Average(Lots);

    /// <summary>주어진 Lot들의 평균 Cycle Time (예: Hot Lot만 따로 볼 때).</summary>
    public static TimeSpan Average(IEnumerable<LotResult> lots)
    {
        var list = lots.ToList();
        return list.Count == 0 ? TimeSpan.Zero : TimeSpan.FromTicks((long)list.Average(l => l.CycleTime.Ticks));
    }
}

using APSFlow.Engine.Dispatching;

namespace APSFlow.Engine.Simulation;

/// <summary>
/// Lot 하나가 장비 하나에서 Step 하나를 처리한 기록 (Gantt 막대 1개에 해당).
/// Start ~ ProcessStart 구간은 셋업, ProcessStart ~ End 구간은 실제 공정.
/// Reason : 가중합 규칙처럼 사유를 남기는 규칙이면 이 Lot을 고른 이유 (아니면 null).
/// BatchId : 배치 장비에서 함께 처리한 묶음 번호 (같은 BatchId의 기록은 장비·시각이 같다), BatchSize : 그 묶음의 Lot 수.
/// Frozen : Frozen 구간 때문에 이전 계획 그대로 고정된 작업.
/// </summary>
public sealed record OperationRecord(
    string LotId,
    string StepId,
    string ToolGroupId,
    string ToolId,
    TimeSpan QueueEntered,
    TimeSpan Start,
    TimeSpan End,
    TimeSpan SetupTime = default,
    DispatchReason? Reason = null,
    TimeSpan Interrupted = default,
    string? BatchId = null,
    int BatchSize = 1,
    bool Frozen = false)
{
    public TimeSpan WaitTime => Start - QueueEntered;
    public TimeSpan ProcessStart => Start + SetupTime;
    /// <summary>실제 공정 시간 (고장으로 멈춘 시간 Interrupted는 제외).</summary>
    public TimeSpan ProcessTime => End - ProcessStart - Interrupted;

    /// <summary>장비 사용 1회를 가리키는 키 (배치는 묶음 전체가 한 번).</summary>
    public string UseKey => BatchId ?? $"{LotId}/{StepId}";
}

/// <summary>Q-time 제약을 어긴 기록.</summary>
public sealed record QTimeViolation(string LotId, string FromStepId, string ToStepId, TimeSpan Limit, TimeSpan Actual)
{
    /// <summary>제한을 초과한 시간.</summary>
    public TimeSpan Excess => Actual - Limit;
}

/// <summary>Lot 하나의 최종 결과. DueTime이 null이면 납기 없음. StartStepIndex > 0이면 계획 시작 때 이미 공정 중이던 재공 Lot.</summary>
public sealed record LotResult(
    string LotId, int Priority, TimeSpan ReleaseTime, TimeSpan CompletionTime, TimeSpan TotalWaitTime,
    TimeSpan? DueTime = null, string RouteId = "", int StartStepIndex = 0)
{
    /// <summary>계획 시작 전에 이미 공장 안에 있던 재공(WIP) Lot인지.</summary>
    public bool IsWip => StartStepIndex > 0;

    /// <summary>투입(재공 Lot은 계획 시작)부터 완료까지 걸린 시간 (Cycle Time, TAT).</summary>
    public TimeSpan CycleTime => CompletionTime - ReleaseTime;

    /// <summary>납기 지연 시간 (납기 전에 끝났거나 납기가 없으면 0).</summary>
    public TimeSpan Tardiness => DueTime is { } due && CompletionTime > due ? CompletionTime - due : TimeSpan.Zero;

    /// <summary>납기 준수 여부 (납기가 없으면 null).</summary>
    public bool? OnTime => DueTime is null ? null : CompletionTime <= DueTime;
}

/// <summary>
/// 장비 하나의 가동 결과.
/// BusyTime : 실제 공정 시간 합계, SetupTime : 셋업 시간 합계 (Makespan 대비 비율로 Utilization / SetupRatio 계산).
/// E10 : 관측 기간(0 ~ Makespan)을 SEMI E10 상태별로 나눈 시간.
/// </summary>
public sealed record ToolResult(
    string ToolId, string ToolGroupId,
    TimeSpan BusyTime, TimeSpan SetupTime, int SetupCount,
    double Utilization, double SetupRatio,
    E10Breakdown E10);

/// <summary>장비 그룹 하나의 E10 결과 (소속 장비들의 상태 시간 합계).</summary>
public sealed record ToolGroupResult(string ToolGroupId, int ToolCount, E10Breakdown E10);

/// <summary>시뮬레이션 전체 결과와 KPI.</summary>
public sealed class SimulationResult
{
    public SimulationResult(string ruleName, IReadOnlyList<OperationRecord> operations,
        IReadOnlyList<LotResult> lots, IEnumerable<(string ToolId, string ToolGroupId)> tools,
        IReadOnlyList<QTimeViolation>? qTimeViolations = null, IReadOnlyList<Model.Downtime>? downtimes = null)
    {
        RuleName = ruleName;
        QTimeViolations = qTimeViolations ?? [];
        Operations = operations;
        Lots = lots;
        Makespan = lots.Count == 0 ? TimeSpan.Zero : lots.Max(l => l.CompletionTime);

        // 관측 기간(0 ~ Makespan)으로 자른 정지 구간
        Downtimes = (downtimes ?? [])
            .Where(d => d.Start < Makespan)
            .Select(d => d.End <= Makespan ? d : new Model.Downtime(d.ToolId, d.Start, Makespan - d.Start, d.Kind, d.Note))
            .ToList();

        Tools = tools.Select(t =>
        {
            // 배치는 Lot 여러 개가 장비를 한 번 쓰므로 묶음당 한 번만 센다
            var ops = operations.Where(o => o.ToolId == t.ToolId).DistinctBy(o => o.UseKey).ToList();
            var busy = ops.Aggregate(TimeSpan.Zero, (sum, o) => sum + o.ProcessTime);
            var setup = ops.Aggregate(TimeSpan.Zero, (sum, o) => sum + o.SetupTime);
            var setupCount = ops.Count(o => o.SetupTime > TimeSpan.Zero);
            double Ratio(TimeSpan x) => Makespan == TimeSpan.Zero ? 0 : x / Makespan;

            // 장비는 한 번에 작업 1개(Lot 1개 또는 배치 1개)를 처리하므로 공정 / 셋업 / 대기 중 하나 → 남는 시간은 모두 대기(Standby).
            // E10에서 셋업은 계획 정지(Scheduled Downtime)로 분류한다.
            // 관측 기간(0 ~ Makespan) 안의 정지 시간만 집계
            TimeSpan Down(Model.DowntimeKind kind) => Downtimes
                .Where(d => d.ToolId == t.ToolId && d.Kind == kind)
                .Aggregate(TimeSpan.Zero, (sum, d) => sum + d.Duration);
            var pm = Down(Model.DowntimeKind.Scheduled);
            var breakdown = Down(Model.DowntimeKind.Unscheduled);

            var e10 = E10Breakdown.Zero with
            {
                Productive = busy,
                ScheduledDown = setup + pm,
                UnscheduledDown = breakdown,
                Standby = Makespan - busy - setup - pm - breakdown,
            };
            return new ToolResult(t.ToolId, t.ToolGroupId, busy, setup, setupCount, Ratio(busy), Ratio(setup), e10);
        }).ToList();

        ToolGroups = Tools
            .GroupBy(t => t.ToolGroupId)
            .Select(g => new ToolGroupResult(g.Key, g.Count(), g.Aggregate(E10Breakdown.Zero, (sum, t) => sum + t.E10)))
            .ToList();
    }

    public string RuleName { get; }
    public IReadOnlyList<OperationRecord> Operations { get; }
    public IReadOnlyList<LotResult> Lots { get; }
    public IReadOnlyList<ToolResult> Tools { get; }

    /// <summary>장비 그룹별 E10 결과 (장비 등록 순서대로).</summary>
    public IReadOnlyList<ToolGroupResult> ToolGroups { get; }
    public IReadOnlyList<QTimeViolation> QTimeViolations { get; }

    /// <summary>관측 기간(0 ~ Makespan) 안의 장비 정지 구간.</summary>
    public IReadOnlyList<Model.Downtime> Downtimes { get; }

    /// <summary>시뮬레이션 시작부터 마지막 Lot 완료까지 걸린 시간.</summary>
    public TimeSpan Makespan { get; }

    public TimeSpan AverageCycleTime => Average(Lots);

    /// <summary>납기 준수율 (납기가 있는 Lot 중 납기 안에 끝난 비율). 납기 있는 Lot이 없으면 1.</summary>
    public double OnTimeRate => Lots.Count(l => l.OnTime is not null) is var n and > 0
        ? Lots.Count(l => l.OnTime == true) / (double)n
        : 1.0;

    /// <summary>납기 지연 Lot 수.</summary>
    public int LateLotCount => Lots.Count(l => l.OnTime == false);

    /// <summary>총 납기 지연 시간 (모든 Lot의 Tardiness 합).</summary>
    public TimeSpan TotalTardiness => Lots.Aggregate(TimeSpan.Zero, (sum, l) => sum + l.Tardiness);

    public int TotalSetupCount => Tools.Sum(t => t.SetupCount);
    public TimeSpan TotalSetupTime => Tools.Aggregate(TimeSpan.Zero, (sum, t) => sum + t.SetupTime);

    /// <summary>주어진 Lot들의 평균 Cycle Time (예 : Hot Lot만 따로 볼 때).</summary>
    public static TimeSpan Average(IEnumerable<LotResult> lots)
    {
        var list = lots.ToList();
        return list.Count == 0 ? TimeSpan.Zero : TimeSpan.FromTicks((long)list.Average(l => l.CycleTime.Ticks));
    }
}
